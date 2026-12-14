export const LEFT_EYE_EAR_INDICES = [362, 385, 387, 263, 373, 380];
export const RIGHT_EYE_EAR_INDICES = [33, 160, 158, 133, 153, 144];

export const BLINK_INSTRUCTIONS = {
  POSITION_FACE: "Position your face inside the frame.",
  LOOK_DIRECTLY: "Look directly at the camera.",
  BLINK_ONCE: "Blink once.",
  BLINK_SECOND: "Blink one more time.",
  COMPLETED: "Blink verification completed.",
  EYES_CLOSED_TOO_LONG: "Open your eyes and perform a natural blink.",
};

const distance2D = (a, b) => {
  if (!a || !b) return 0;
  const dx = Number(a.x) - Number(b.x);
  const dy = Number(a.y) - Number(b.y);
  return Math.hypot(dx, dy);
};

export const computeEyeAspectRatio = (landmarks, indices) => {
  if (!Array.isArray(landmarks) || !Array.isArray(indices) || indices.length !== 6) {
    return null;
  }

  const p1 = landmarks[indices[0]];
  const p2 = landmarks[indices[1]];
  const p3 = landmarks[indices[2]];
  const p4 = landmarks[indices[3]];
  const p5 = landmarks[indices[4]];
  const p6 = landmarks[indices[5]];

  if (!p1 || !p2 || !p3 || !p4 || !p5 || !p6) {
    return null;
  }

  const horizontal = distance2D(p1, p4);
  if (!Number.isFinite(horizontal) || horizontal <= 1e-5) {
    return null;
  }

  const verticalA = distance2D(p2, p6);
  const verticalB = distance2D(p3, p5);
  const ear = (verticalA + verticalB) / (2 * horizontal);

  return Number.isFinite(ear) ? ear : null;
};

export const computeBothEyesEAR = (landmarks, blendshapes = null) => {
  const leftEar = computeEyeAspectRatio(landmarks, LEFT_EYE_EAR_INDICES);
  const rightEar = computeEyeAspectRatio(landmarks, RIGHT_EYE_EAR_INDICES);

  if (leftEar === null || rightEar === null) {
    return null;
  }

  let eyeBlinkLeftScore = 0;
  let eyeBlinkRightScore = 0;

  if (Array.isArray(blendshapes) && blendshapes.length > 0) {
    const categories = blendshapes[0]?.categories || [];
    for (const cat of categories) {
      if (cat?.categoryName === "eyeBlinkLeft") {
        eyeBlinkLeftScore = Number(cat.score || 0);
      } else if (cat?.categoryName === "eyeBlinkRight") {
        eyeBlinkRightScore = Number(cat.score || 0);
      }
    }
  }

  return {
    leftEar,
    rightEar,
    averageEar: (leftEar + rightEar) / 2,
    eyeBlinkLeftScore,
    eyeBlinkRightScore,
  };
};

export const getLandmarksBounds = (landmarks) => {
  if (!Array.isArray(landmarks) || landmarks.length === 0) {
    return null;
  }

  let left = 1;
  let right = 0;
  let top = 1;
  let bottom = 0;

  for (const point of landmarks) {
    if (!point || !Number.isFinite(point.x) || !Number.isFinite(point.y)) {
      continue;
    }
    if (point.x < left) left = point.x;
    if (point.x > right) right = point.x;
    if (point.y < top) top = point.y;
    if (point.y > bottom) bottom = point.y;
  }

  if (right <= left || bottom <= top) {
    return null;
  }

  return {
    left,
    right,
    top,
    bottom,
    centerX: (left + right) / 2,
    centerY: (top + bottom) / 2,
    area: (right - left) * (bottom - top),
  };
};

export const isLookingDirectlyAtCamera = (landmarks) => {
  if (!Array.isArray(landmarks) || landmarks.length < 455) {
    return false;
  }

  const nose = landmarks[1];
  const leftCheek = landmarks[234];
  const rightCheek = landmarks[454];
  const forehead = landmarks[10];
  const chin = landmarks[152];

  if (!nose || !leftCheek || !rightCheek || !forehead || !chin) {
    return false;
  }

  const faceWidth = Math.abs(rightCheek.x - leftCheek.x);
  const faceHeight = Math.abs(chin.y - forehead.y);

  if (faceWidth < 0.08 || faceHeight < 0.1) {
    return false;
  }

  const cheekMidX = (leftCheek.x + rightCheek.x) / 2;
  const yawOffset = Math.abs(nose.x - cheekMidX) / faceWidth;

  const verticalMidY = (forehead.y + chin.y) / 2;
  const pitchOffset = Math.abs(nose.y - verticalMidY) / faceHeight;

  return yawOffset <= 0.16 && pitchOffset <= 0.22;
};

export const createBlinkDetector = ({
  requiredBlinks = 2,
  defaultClosedEar = 0.2,
  defaultOpenEar = 0.245,
  minBlinkDurationMs = 50,
  maxBlinkDurationMs = 900,
  cooldownMs = 400,
  maxHeadMovementDelta = 0.06,
} = {}) => {
  let blinkCount = 0;
  let eyeState = "open";
  let closedStartedAt = null;
  let lastBlinkAt = -Infinity;
  let baselineOpenSamples = [];
  let previousCenter = null;
  let longClosureDetected = false;
  let completed = false;

  const getThresholds = () => {
    if (baselineOpenSamples.length < 4) {
      return {
        closedThreshold: defaultClosedEar,
        openThreshold: defaultOpenEar,
      };
    }

    const avgOpen =
      baselineOpenSamples.reduce((sum, val) => sum + val, 0) /
      baselineOpenSamples.length;

    const closedThreshold = Math.max(0.15, Math.min(0.24, avgOpen * 0.74));
    const openThreshold = Math.max(closedThreshold + 0.03, avgOpen * 0.84);

    return { closedThreshold, openThreshold };
  };

  const resetClosedState = () => {
    eyeState = "open";
    closedStartedAt = null;
    longClosureDetected = false;
  };

  const reset = () => {
    blinkCount = 0;
    eyeState = "open";
    closedStartedAt = null;
    lastBlinkAt = -Infinity;
    baselineOpenSamples = [];
    previousCenter = null;
    longClosureDetected = false;
    completed = false;
  };

  const processFrame = ({
    faceCount = 0,
    landmarks = null,
    blendshapes = null,
    positionValid = true,
    qualityValid = true,
    timestamp = Date.now(),
  } = {}) => {
    if (completed) {
      return {
        blinkCount,
        requiredBlinks,
        completed: true,
        eyeState,
        instruction: BLINK_INSTRUCTIONS.COMPLETED,
        ear: null,
      };
    }

    if (faceCount !== 1 || !landmarks || !positionValid || !qualityValid) {
      resetClosedState();
      previousCenter = null;
      return {
        blinkCount,
        requiredBlinks,
        completed: false,
        eyeState: "open",
        instruction: BLINK_INSTRUCTIONS.POSITION_FACE,
        ear: null,
      };
    }

    if (!isLookingDirectlyAtCamera(landmarks)) {
      resetClosedState();
      return {
        blinkCount,
        requiredBlinks,
        completed: false,
        eyeState: "open",
        instruction: BLINK_INSTRUCTIONS.LOOK_DIRECTLY,
        ear: null,
      };
    }

    const bounds = getLandmarksBounds(landmarks);
    if (bounds && previousCenter) {
      const movement = Math.hypot(
        bounds.centerX - previousCenter.x,
        bounds.centerY - previousCenter.y
      );
      if (movement > maxHeadMovementDelta) {
        previousCenter = { x: bounds.centerX, y: bounds.centerY };
        resetClosedState();
        return {
          blinkCount,
          requiredBlinks,
          completed: false,
          eyeState: "open",
          instruction: BLINK_INSTRUCTIONS.LOOK_DIRECTLY,
          ear: null,
        };
      }
    }

    if (bounds) {
      previousCenter = { x: bounds.centerX, y: bounds.centerY };
    }

    const earMetrics = computeBothEyesEAR(landmarks, blendshapes);
    if (!earMetrics) {
      resetClosedState();
      return {
        blinkCount,
        requiredBlinks,
        completed: false,
        eyeState: "open",
        instruction: BLINK_INSTRUCTIONS.POSITION_FACE,
        ear: null,
      };
    }

    const { leftEar, rightEar, averageEar, eyeBlinkLeftScore, eyeBlinkRightScore } = earMetrics;
    const { closedThreshold, openThreshold } = getThresholds();

    const blendshapeClosed = eyeBlinkLeftScore >= 0.45 && eyeBlinkRightScore >= 0.45;
    const bothEyesClosed =
      (leftEar <= closedThreshold && rightEar <= closedThreshold) ||
      (averageEar <= closedThreshold + 0.015 && blendshapeClosed);

    const bothEyesOpen = leftEar >= openThreshold && rightEar >= openThreshold;

    if (eyeState === "open") {
      if (bothEyesOpen) {
        if (baselineOpenSamples.length < 15) {
          baselineOpenSamples.push(averageEar);
        }
      } else if (bothEyesClosed && timestamp - lastBlinkAt >= cooldownMs) {
        eyeState = "closed";
        closedStartedAt = timestamp;
        longClosureDetected = false;
      }
    } else if (eyeState === "closed") {
      const closedDuration = timestamp - (closedStartedAt ?? timestamp);

      if (closedDuration > maxBlinkDurationMs) {
        longClosureDetected = true;
      }

      if (bothEyesOpen) {
        if (!longClosureDetected && closedDuration >= minBlinkDurationMs) {
          blinkCount += 1;
          lastBlinkAt = timestamp;
          if (blinkCount >= requiredBlinks) {
            completed = true;
          }
        }
        resetClosedState();
      }
    }

    const instruction = completed
      ? BLINK_INSTRUCTIONS.COMPLETED
      : longClosureDetected
        ? BLINK_INSTRUCTIONS.EYES_CLOSED_TOO_LONG
        : blinkCount === 0
          ? BLINK_INSTRUCTIONS.BLINK_ONCE
          : BLINK_INSTRUCTIONS.BLINK_SECOND;

    return {
      blinkCount,
      requiredBlinks,
      completed,
      eyeState,
      longClosureDetected,
      instruction,
      ear: Number(averageEar.toFixed(3)),
    };
  };

  return {
    processFrame,
    reset,
    getState: () => ({
      blinkCount,
      requiredBlinks,
      completed,
      eyeState,
      longClosureDetected,
    }),
  };
};
