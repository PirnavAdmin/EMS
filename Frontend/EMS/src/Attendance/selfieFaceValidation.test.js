import assert from "node:assert/strict";
import test from "node:test";
import {
  getFaceBounds,
  getFaceCountMessage,
  getFacePositionMessage,
  getImageQualityMessage,
  hasStablePosition
} from "./selfieFaceValidation.js";

const makeFacePrediction = () => ({
  topLeft: [192, 100],
  bottomRight: [448, 380],
  landmarks: [
    [240, 190],
    [400, 190],
    [320, 225],
    [320, 280],
    [210, 230],
    [430, 230]
  ]
});

const makeImagePixels = (pixelValue) => {
  const pixels = new Uint8ClampedArray(64 * 64 * 4);
  for (let offset = 0; offset < pixels.length; offset += 4) {
    pixels[offset] = pixelValue;
    pixels[offset + 1] = pixelValue;
    pixels[offset + 2] = pixelValue;
    pixels[offset + 3] = 255;
  }
  return pixels;
};

test("face count guidance allows capture only for one face", () => {
  assert.equal(getFaceCountMessage(0), "No face detected. Please position your face in the camera.");
  assert.equal(getFaceCountMessage(1), "");
  assert.equal(getFaceCountMessage(2), "Multiple faces detected. Only one person should be visible.");
});

test("face bounds require eye, nose, and mouth keypoints", () => {
  const prediction = makeFacePrediction();
  const bounds = getFaceBounds(prediction, 640, 480);

  assert.ok(bounds);
  assert.ok(Math.abs(bounds.centerX - 0.5) < 0.001);
  assert.ok(Math.abs(bounds.centerY - 0.5) < 0.001);
  assert.equal(getFaceBounds({ ...prediction, landmarks: [] }, 640, 480), null);

  prediction.landmarks[2] = [600, 225];
  assert.equal(getFaceBounds(prediction, 640, 480), null);
});

test("position checks reject cropped, undersized, oversized, and off-center faces", () => {
  const bounds = getFaceBounds(makeFacePrediction(), 640, 480);

  assert.equal(getFacePositionMessage(bounds), "");
  assert.match(getFacePositionMessage({ ...bounds, left: 0 }), /cut off/);
  assert.equal(getFacePositionMessage({ ...bounds, area: 0.05 }), "Move closer.");
  assert.equal(getFacePositionMessage({ ...bounds, area: 0.7 }), "Move farther away.");
  assert.equal(getFacePositionMessage({ ...bounds, centerX: 0.8 }), "Center your face.");
});

test("stability rejects changed position and accepts consecutive steady frames", () => {
  const bounds = getFaceBounds(makeFacePrediction(), 640, 480);

  assert.equal(hasStablePosition(bounds, null), true);
  assert.equal(hasStablePosition({ ...bounds, centerX: 0.55 }, bounds), false);
  assert.equal(hasStablePosition({ ...bounds, centerX: 0.52 }, bounds), true);
});

test("image quality checks detect poor lighting and blur", () => {
  assert.match(getImageQualityMessage(makeImagePixels(20)), /Lighting is too low/);
  assert.match(getImageQualityMessage(makeImagePixels(245)), /Lighting is too bright/);
  assert.match(getImageQualityMessage(makeImagePixels(120)), /blurry/);

  const detailedPixels = makeImagePixels(0);
  for (let row = 0; row < 64; row += 1) {
    for (let column = 0; column < 64; column += 1) {
      const value = column % 8 < 4 ? 60 : 190;
      const offset = (row * 64 + column) * 4;
      detailedPixels[offset] = value;
      detailedPixels[offset + 1] = value;
      detailedPixels[offset + 2] = value;
    }
  }
  assert.equal(getImageQualityMessage(detailedPixels), "");
});
