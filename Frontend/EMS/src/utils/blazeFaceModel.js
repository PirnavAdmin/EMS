let blazeFaceModelPromise = null;
let activeModelUsers = 0;

const loadScript = (source, errorMessage) =>
  new Promise((resolve, reject) => {
    const script = document.createElement("script");
    script.src = source;
    script.async = true;
    script.onload = resolve;
    script.onerror = () => reject(new Error(errorMessage));
    document.head.appendChild(script);
  });

const loadBlazeFaceModel = async () => {
  if (window.blazeface && typeof window.blazeface.load === "function") {
    return window.blazeface.load();
  }

  if (!window.tf) {
    await loadScript(
      "https://cdn.jsdelivr.net/npm/@tensorflow/tfjs@4.17.0/dist/tf.min.js",
      "Failed to load TensorFlow.js"
    );
  }

  if (!window.blazeface) {
    await loadScript(
      "https://cdn.jsdelivr.net/npm/@tensorflow-models/blazeface@0.0.7/dist/blazeface.min.js",
      "Failed to load BlazeFace detector"
    );
  }

  return window.blazeface.load();
};

const getBlazeFaceModel = () => {
  if (!blazeFaceModelPromise) {
    blazeFaceModelPromise = loadBlazeFaceModel().catch((error) => {
      blazeFaceModelPromise = null;
      throw error;
    });
  }
  return blazeFaceModelPromise;
};

export const acquireBlazeFaceModel = async () => {
  const model = await getBlazeFaceModel();
  activeModelUsers += 1;
  let released = false;

  return {
    model,
    release: () => {
      if (released) {
        return;
      }

      released = true;
      activeModelUsers -= 1;
      if (activeModelUsers === 0) {
        model.dispose?.();
        blazeFaceModelPromise = null;
      }
    }
  };
};
