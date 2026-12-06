const MIN_FACE_AREA = 0.1;
const MAX_FACE_AREA = 0.55;

export const REQUIRED_STABLE_FRAMES = 4;
export const DETECTION_INTERVAL_MS = 220;
export const MIN_FACE_CONFIDENCE = 0.7;

export const getFaceCountMessage = (faceCount) => {
  if (faceCount === 0) {
    return "No face detected. Please position your face in the camera.";
  }
  if (faceCount > 1) {
    return "Multiple faces detected. Only one person should be visible.";
  }
  return "";
};

export const getFaceBounds = (face, frameWidth, frameHeight) => {
  const { topLeft, bottomRight, landmarks } = face || {};
  const requiredLandmarks = Array.isArray(landmarks) ? landmarks.slice(0, 4) : [];
  const points = [topLeft, bottomRight, ...requiredLandmarks];

  if (
    !frameWidth ||
    !frameHeight ||
    requiredLandmarks.length < 4 ||
    points.some(
      (point) =>
        !Array.isArray(point) ||
        !Number.isFinite(point[0]) ||
        !Number.isFinite(point[1])
    )
  ) {
    return null;
  }

  const leftEye = requiredLandmarks[0];
  const rightEye = requiredLandmarks[1];
  const nose = requiredLandmarks[2];
  const mouth = requiredLandmarks[3];
  const bounds = {
    left: Math.min(topLeft[0], bottomRight[0]) / frameWidth,
    right: Math.max(topLeft[0], bottomRight[0]) / frameWidth,
    top: Math.min(topLeft[1], bottomRight[1]) / frameHeight,
    bottom: Math.max(topLeft[1], bottomRight[1]) / frameHeight
  };
  const leftEyeX = leftEye[0] / frameWidth;
  const rightEyeX = rightEye[0] / frameWidth;
  const noseX = nose[0] / frameWidth;
  const noseY = nose[1] / frameHeight;
  const mouthY = mouth[1] / frameHeight;

  if (
    Math.abs(leftEyeX - rightEyeX) < 0.06 ||
    noseX < Math.min(leftEyeX, rightEyeX) - 0.12 ||
    noseX > Math.max(leftEyeX, rightEyeX) + 0.12 ||
    mouthY <= noseY
  ) {
    return null;
  }

  return {
    ...bounds,
    centerX: (bounds.left + bounds.right) / 2,
    centerY: (bounds.top + bounds.bottom) / 2,
    area: (bounds.right - bounds.left) * (bounds.bottom - bounds.top)
  };
};

export const getFacePositionMessage = (bounds) => {
  if (
    bounds.left < 0.015 ||
    bounds.right > 0.985 ||
    bounds.top < 0.015 ||
    bounds.bottom > 0.985
  ) {
    return "Your face is cut off. Move back so your whole face is visible.";
  }
  if (bounds.area < MIN_FACE_AREA) {
    return "Move closer.";
  }
  if (bounds.area > MAX_FACE_AREA) {
    return "Move farther away.";
  }
  if (Math.abs(bounds.centerX - 0.5) > 0.15 || Math.abs(bounds.centerY - 0.5) > 0.2) {
    return "Center your face.";
  }
  return "";
};

export const getImageQualityMessage = (rgbaPixels) => {
  const luminance = new Float32Array(rgbaPixels.length / 4);
  let totalLuminance = 0;

  for (let pixel = 0; pixel < luminance.length; pixel += 1) {
    const offset = pixel * 4;
    const value = 0.299 * rgbaPixels[offset] +
      0.587 * rgbaPixels[offset + 1] +
      0.114 * rgbaPixels[offset + 2];
    luminance[pixel] = value;
    totalLuminance += value;
  }

  const averageLuminance = totalLuminance / luminance.length;
  if (averageLuminance < 45) {
    return "Lighting is too low. Move to a brighter area.";
  }
  if (averageLuminance > 235) {
    return "Lighting is too bright. Reduce glare and try again.";
  }

  const side = Math.sqrt(luminance.length);
  let laplacianTotal = 0;
  let laplacianSquaredTotal = 0;
  let sampleCount = 0;

  for (let row = 1; row < side - 1; row += 1) {
    for (let column = 1; column < side - 1; column += 1) {
      const index = row * side + column;
      const laplacian =
        luminance[index - side] +
        luminance[index + side] +
        luminance[index - 1] +
        luminance[index + 1] -
        4 * luminance[index];
      laplacianTotal += laplacian;
      laplacianSquaredTotal += laplacian * laplacian;
      sampleCount += 1;
    }
  }

  const laplacianMean = laplacianTotal / sampleCount;
  const laplacianVariance = laplacianSquaredTotal / sampleCount - laplacianMean ** 2;
  return laplacianVariance < 12
    ? "Image looks blurry. Hold the camera steady and try again."
    : "";
};

export const hasStablePosition = (current, previous) => {
  if (!previous) {
    return true;
  }

  return (
    Math.abs(current.centerX - previous.centerX) <= 0.04 &&
    Math.abs(current.centerY - previous.centerY) <= 0.04 &&
    Math.abs(current.area - previous.area) <= Math.max(previous.area * 0.25, 0.025)
  );
};
