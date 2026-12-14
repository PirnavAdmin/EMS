import { FaceLandmarker, FilesetResolver } from "@mediapipe/tasks-vision";
import {
  getFaceCountMessage,
  getFacePositionMessage,
  getImageQualityMessage,
} from "./selfieFaceValidation";
import {
  BLINK_INSTRUCTIONS,
  createBlinkDetector,
  getLandmarksBounds,
} from "./BlinkDetector";

const LOCAL_WASM_PATH = "/mediapipe/wasm";
const CDN_WASM_PATH = "https://cdn.jsdelivr.net/npm/@mediapipe/tasks-vision@1.3.0/wasm";
const DEFAULT_MODEL_URL =
  import.meta.env.VITE_MEDIAPIPE_FACE_LANDMARKER_MODEL_URL ||
  "https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task";

let sharedLandmarkerPromise = null;
let lastLandmarkerTimestampMs = 0;
let reusableQualityCanvas = null;
let reusableQualityCtx = null;

const getReusableQualityContext = () => {
  if (typeof document === "undefined") {
    return null;
  }
  if (!reusableQualityCanvas) {
    reusableQualityCanvas = document.createElement("canvas");
    reusableQualityCanvas.width = 64;
    reusableQualityCanvas.height = 64;
    reusableQualityCtx = reusableQualityCanvas.getContext("2d", { willReadFrequently: true });
  }
  return reusableQualityCtx;
};

const createVisionFileset = async () => {
  try {
    return await FilesetResolver.forVisionTasks(LOCAL_WASM_PATH);
  } catch {
    return await FilesetResolver.forVisionTasks(CDN_WASM_PATH);
  }
};

const loadFaceLandmarker = async () => {
  const vision = await createVisionFileset();
  const baseOptions = {
    modelAssetPath: DEFAULT_MODEL_URL,
  };

  try {
    return await FaceLandmarker.createFromOptions(vision, {
      baseOptions: { ...baseOptions, delegate: "GPU" },
      runningMode: "VIDEO",
      numFaces: 2,
      minFaceDetectionConfidence: 0.55,
      minFacePresenceConfidence: 0.55,
      minTrackingConfidence: 0.55,
      outputFaceBlendshapes: true,
    });
  } catch {
    return await FaceLandmarker.createFromOptions(vision, {
      baseOptions: { ...baseOptions, delegate: "CPU" },
      runningMode: "VIDEO",
      numFaces: 2,
      minFaceDetectionConfidence: 0.55,
      minFacePresenceConfidence: 0.55,
      minTrackingConfidence: 0.55,
      outputFaceBlendshapes: true,
    });
  }
};

const getOrCreateFaceLandmarker = async () => {
  if (!sharedLandmarkerPromise) {
    sharedLandmarkerPromise = loadFaceLandmarker().catch((error) => {
      sharedLandmarkerPromise = null;
      throw error;
    });
  }
  return sharedLandmarkerPromise;
};

export const preloadFaceLandmarker = () => {
  getOrCreateFaceLandmarker().catch(() => null);
};

export const acquireFaceLandmarker = async () => {
  const landmarker = await getOrCreateFaceLandmarker();

  return {
    landmarker,
    // Keep the loaded model warm across verification/retry flows so subsequent openings start immediately.
    release: () => {},
  };
};

const assessVideoFaceQuality = (video, bounds) => {
  const ctx = getReusableQualityContext();
  if (!ctx || !video.videoWidth || !video.videoHeight) {
    return "";
  }

  const x = Math.max(0, Math.floor(bounds.left * video.videoWidth));
  const y = Math.max(0, Math.floor(bounds.top * video.videoHeight));
  const width = Math.min(
    video.videoWidth - x,
    Math.ceil((bounds.right - bounds.left) * video.videoWidth)
  );
  const height = Math.min(
    video.videoHeight - y,
    Math.ceil((bounds.bottom - bounds.top) * video.videoHeight)
  );

  if (width <= 0 || height <= 0) {
    return "Adjust your position so your full face is visible.";
  }

  ctx.drawImage(video, x, y, width, height, 0, 0, 64, 64);
  const { data } = ctx.getImageData(0, 0, 64, 64);
  return getImageQualityMessage(data);
};

export const captureVideoFrameBlob = (video, { maxDimension = 640, quality = 0.86 } = {}) =>
  new Promise((resolve, reject) => {
    if (!video?.videoWidth || !video?.videoHeight) {
      reject(new Error("Camera frame is not ready."));
      return;
    }

    const longestSide = Math.max(video.videoWidth, video.videoHeight);
    const scale = longestSide > maxDimension ? maxDimension / longestSide : 1;

    const canvas = document.createElement("canvas");
    canvas.width = Math.max(1, Math.round(video.videoWidth * scale));
    canvas.height = Math.max(1, Math.round(video.videoHeight * scale));
    const ctx = canvas.getContext("2d");
    if (!ctx) {
      reject(new Error("Canvas capture is unavailable in this browser."));
      return;
    }

    ctx.drawImage(video, 0, 0, canvas.width, canvas.height);
    canvas.toBlob(
      (blob) => {
        if (!blob) {
          reject(new Error("Unable to capture face image."));
          return;
        }
        resolve(blob);
      },
      "image/jpeg",
      quality
    );
  });

export const createBlinkDetectionSession = ({
  requiredBlinks = 2,
  onUpdate,
} = {}) => {
  const detector = createBlinkDetector({ requiredBlinks });
  let lastUiSignature = "";

  const emitUpdate = (payload) => {
    const signature = `${payload.blinkCount}|${payload.completed}|${payload.faceReady}|${payload.qualityMessage || ""}|${payload.instruction || ""}`;
    if (payload.completed || signature !== lastUiSignature) {
      lastUiSignature = signature;
      onUpdate?.(payload);
    }
  };

  const SECONDARY_FACE_MIN_FRAME_AREA = 0.03;
  const SECONDARY_FACE_MIN_AREA_RATIO = 0.4;

  const evaluateVideoFrame = (landmarker, video, timestamp) => {
    const safeTimestamp = Math.max(
      Math.round(Number.isFinite(timestamp) ? timestamp : Date.now()),
      lastLandmarkerTimestampMs + 1
    );
    lastLandmarkerTimestampMs = safeTimestamp;

    const inferStart = typeof performance !== "undefined" ? performance.now() : Date.now();
    const result = landmarker.detectForVideo(video, safeTimestamp);
    const faceDetectionMs = Math.max(
      0,
      Math.round((typeof performance !== "undefined" ? performance.now() : Date.now()) - inferStart)
    );
    const allFaces = result?.faceLandmarks || [];

    const rankedFaces = allFaces
      .map((landmarks) => ({
        landmarks,
        bounds: getLandmarksBounds(landmarks),
      }))
      .filter((item) => item.bounds)
      .sort((a, b) => b.bounds.area - a.bounds.area);

    const primaryEntry = rankedFaces[0] || null;
    const competingFaces = primaryEntry
      ? rankedFaces
          .slice(1)
          .filter(
            (item) =>
              item.bounds.area >= SECONDARY_FACE_MIN_FRAME_AREA &&
              primaryEntry.bounds.area > 0 &&
              item.bounds.area >=
                primaryEntry.bounds.area * SECONDARY_FACE_MIN_AREA_RATIO
          )
      : [];

    const faceCount = primaryEntry ? 1 + competingFaces.length : 0;

    const countMessage = getFaceCountMessage(faceCount);
    if (countMessage) {
      const state = detector.processFrame({
        faceCount,
        landmarks: null,
        positionValid: false,
        qualityValid: false,
        timestamp,
      });

      const payload = {
        ...state,
        faceCount,
        faceDetectionMs,
        faceReady: false,
        qualityMessage: countMessage,
        instruction: BLINK_INSTRUCTIONS.POSITION_FACE,
      };
      emitUpdate(payload);
      return payload;
    }

    const primaryLandmarks = primaryEntry.landmarks;
    const bounds = primaryEntry.bounds;
    if (!bounds) {
      const state = detector.processFrame({
        faceCount: 0,
        landmarks: null,
        positionValid: false,
        qualityValid: false,
        timestamp: safeTimestamp,
      });
      const payload = {
        ...state,
        faceCount: 0,
        faceDetectionMs,
        faceReady: false,
        qualityMessage: "Unable to locate your face clearly. Adjust position and lighting.",
        instruction: BLINK_INSTRUCTIONS.POSITION_FACE,
      };
      emitUpdate(payload);
      return payload;
    }

    const positionMessage = getFacePositionMessage(bounds);
    const qualityMessage = positionMessage ? "" : assessVideoFaceQuality(video, bounds);
    const guidanceWarning = positionMessage || qualityMessage;

    const state = detector.processFrame({
      faceCount: 1,
      landmarks: primaryLandmarks,
      blendshapes: result?.faceBlendshapes,
      positionValid: !positionMessage,
      qualityValid: !qualityMessage,
      timestamp: safeTimestamp,
    });

    const payload = {
      ...state,
      faceCount: 1,
      faceDetectionMs,
      faceReady: !guidanceWarning,
      qualityMessage: guidanceWarning,
    };
    emitUpdate(payload);
    return payload;
  };

  return {
    evaluateVideoFrame,
    reset: () => detector.reset(),
    getState: () => detector.getState(),
  };
};
