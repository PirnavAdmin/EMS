import assert from "node:assert/strict";
import test from "node:test";
import {
  BLINK_INSTRUCTIONS,
  computeBothEyesEAR,
  createBlinkDetector,
  isLookingDirectlyAtCamera,
} from "./BlinkDetector.js";

const buildFaceLandmarks = ({
  leftEyeOpenness = 0.04,
  rightEyeOpenness = 0.04,
  noseX = 0.5,
  centerOffsetX = 0,
} = {}) => {
  const landmarks = new Array(478).fill(null).map(() => ({ x: 0.5 + centerOffsetX, y: 0.5, z: 0 }));

  // Head pose landmarks
  landmarks[1] = { x: noseX + centerOffsetX, y: 0.5, z: 0 }; // nose tip
  landmarks[234] = { x: 0.35 + centerOffsetX, y: 0.5, z: 0 }; // left cheek
  landmarks[454] = { x: 0.65 + centerOffsetX, y: 0.5, z: 0 }; // right cheek
  landmarks[10] = { x: 0.5 + centerOffsetX, y: 0.25, z: 0 }; // forehead
  landmarks[152] = { x: 0.5 + centerOffsetX, y: 0.75, z: 0 }; // chin

  // Left eye: [362, 385, 387, 263, 373, 380]
  landmarks[362] = { x: 0.55 + centerOffsetX, y: 0.42, z: 0 };
  landmarks[263] = { x: 0.65 + centerOffsetX, y: 0.42, z: 0 };
  landmarks[385] = { x: 0.58 + centerOffsetX, y: 0.42 - leftEyeOpenness / 2, z: 0 };
  landmarks[380] = { x: 0.58 + centerOffsetX, y: 0.42 + leftEyeOpenness / 2, z: 0 };
  landmarks[387] = { x: 0.62 + centerOffsetX, y: 0.42 - leftEyeOpenness / 2, z: 0 };
  landmarks[373] = { x: 0.62 + centerOffsetX, y: 0.42 + leftEyeOpenness / 2, z: 0 };

  // Right eye: [33, 160, 158, 133, 153, 144]
  landmarks[33] = { x: 0.35 + centerOffsetX, y: 0.42, z: 0 };
  landmarks[133] = { x: 0.45 + centerOffsetX, y: 0.42, z: 0 };
  landmarks[160] = { x: 0.38 + centerOffsetX, y: 0.42 - rightEyeOpenness / 2, z: 0 };
  landmarks[144] = { x: 0.38 + centerOffsetX, y: 0.42 + rightEyeOpenness / 2, z: 0 };
  landmarks[158] = { x: 0.42 + centerOffsetX, y: 0.42 - rightEyeOpenness / 2, z: 0 };
  landmarks[153] = { x: 0.42 + centerOffsetX, y: 0.42 + rightEyeOpenness / 2, z: 0 };

  return landmarks;
};

test("EAR computation distinguishes open eyes from closed eyes", () => {
  const open = computeBothEyesEAR(buildFaceLandmarks({ leftEyeOpenness: 0.032, rightEyeOpenness: 0.032 }));
  const closed = computeBothEyesEAR(buildFaceLandmarks({ leftEyeOpenness: 0.008, rightEyeOpenness: 0.008 }));

  assert.ok(open && open.averageEar > 0.28);
  assert.ok(closed && closed.averageEar < 0.12);
});

test("head orientation rejects turned-away faces and accepts front-facing gaze", () => {
  assert.equal(isLookingDirectlyAtCamera(buildFaceLandmarks({ noseX: 0.5 })), true);
  assert.equal(isLookingDirectlyAtCamera(buildFaceLandmarks({ noseX: 0.6 })), false);
});

test("no face or multiple faces or poor quality prompts user to position face", () => {
  const detector = createBlinkDetector();

  const noFace = detector.processFrame({ faceCount: 0, timestamp: 100 });
  assert.equal(noFace.instruction, BLINK_INSTRUCTIONS.POSITION_FACE);
  assert.equal(noFace.completed, false);

  const multiFace = detector.processFrame({
    faceCount: 2,
    landmarks: buildFaceLandmarks(),
    timestamp: 200,
  });
  assert.equal(multiFace.instruction, BLINK_INSTRUCTIONS.POSITION_FACE);
  assert.equal(multiFace.completed, false);

  const poorQuality = detector.processFrame({
    faceCount: 1,
    landmarks: buildFaceLandmarks(),
    qualityValid: false,
    timestamp: 300,
  });
  assert.equal(poorQuality.instruction, BLINK_INSTRUCTIONS.POSITION_FACE);
});

test("single blink advances to Blink one more time, double blink completes challenge", () => {
  const detector = createBlinkDetector();
  const openLandmarks = buildFaceLandmarks({ leftEyeOpenness: 0.032, rightEyeOpenness: 0.032 });
  const closedLandmarks = buildFaceLandmarks({ leftEyeOpenness: 0.008, rightEyeOpenness: 0.008 });

  // Calibrate open baseline
  for (let t = 0; t < 400; t += 80) {
    const res = detector.processFrame({ faceCount: 1, landmarks: openLandmarks, timestamp: t });
    assert.equal(res.instruction, BLINK_INSTRUCTIONS.BLINK_ONCE);
  }

  // First blink (close 120ms then open)
  detector.processFrame({ faceCount: 1, landmarks: closedLandmarks, timestamp: 500 });
  const afterOne = detector.processFrame({ faceCount: 1, landmarks: openLandmarks, timestamp: 640 });
  assert.equal(afterOne.blinkCount, 1);
  assert.equal(afterOne.completed, false);
  assert.equal(afterOne.instruction, BLINK_INSTRUCTIONS.BLINK_SECOND);

  // Cooldown check: blink within 200ms should be ignored
  detector.processFrame({ faceCount: 1, landmarks: closedLandmarks, timestamp: 750 });
  const withinCooldown = detector.processFrame({ faceCount: 1, landmarks: openLandmarks, timestamp: 880 });
  assert.equal(withinCooldown.blinkCount, 1);

  // Second valid blink after cooldown
  detector.processFrame({ faceCount: 1, landmarks: closedLandmarks, timestamp: 1200 });
  const afterTwo = detector.processFrame({ faceCount: 1, landmarks: openLandmarks, timestamp: 1350 });
  assert.equal(afterTwo.blinkCount, 2);
  assert.equal(afterTwo.completed, true);
  assert.equal(afterTwo.instruction, BLINK_INSTRUCTIONS.COMPLETED);
});

test("continuously closed eyes do not count as multiple blinks or a valid blink", () => {
  const detector = createBlinkDetector({ maxBlinkDurationMs: 800 });
  const openLandmarks = buildFaceLandmarks({ leftEyeOpenness: 0.032, rightEyeOpenness: 0.032 });
  const closedLandmarks = buildFaceLandmarks({ leftEyeOpenness: 0.008, rightEyeOpenness: 0.008 });

  detector.processFrame({ faceCount: 1, landmarks: openLandmarks, timestamp: 100 });
  detector.processFrame({ faceCount: 1, landmarks: openLandmarks, timestamp: 200 });

  // Keep eyes closed for 1200ms (> maxBlinkDurationMs)
  detector.processFrame({ faceCount: 1, landmarks: closedLandmarks, timestamp: 300 });
  detector.processFrame({ faceCount: 1, landmarks: closedLandmarks, timestamp: 900 });
  const heldShut = detector.processFrame({ faceCount: 1, landmarks: closedLandmarks, timestamp: 1500 });
  assert.equal(heldShut.longClosureDetected, true);
  assert.equal(heldShut.instruction, BLINK_INSTRUCTIONS.EYES_CLOSED_TOO_LONG);

  const reopened = detector.processFrame({ faceCount: 1, landmarks: openLandmarks, timestamp: 1650 });
  assert.equal(reopened.blinkCount, 0);
  assert.equal(reopened.completed, false);
});

test("sudden head or camera movement resets closed state without false blink", () => {
  const detector = createBlinkDetector();
  const openCentered = buildFaceLandmarks({ leftEyeOpenness: 0.032, rightEyeOpenness: 0.032, centerOffsetX: 0 });
  const closedShifted = buildFaceLandmarks({ leftEyeOpenness: 0.008, rightEyeOpenness: 0.008, centerOffsetX: 0.12 });

  detector.processFrame({ faceCount: 1, landmarks: openCentered, timestamp: 100 });
  const moved = detector.processFrame({ faceCount: 1, landmarks: closedShifted, timestamp: 220 });
  assert.equal(moved.eyeState, "open");
  assert.equal(moved.blinkCount, 0);
});
