import React, { useRef, useState } from "react";
import { FaEraser } from "react-icons/fa";

/**
 * Accessible touch & pointer signature capture pad using token-derived stroke color.
 */
function SignaturePad({ value = "", onChange, label = "Consignee Signature", disabled = false }) {
  const canvasRef = useRef(null);
  const drawingRef = useRef(false);
  const [hasDrawn, setHasDrawn] = useState(false);
  const hasStroke = hasDrawn || Boolean(value);

  const getCoords = (event) => {
    const canvas = canvasRef.current;
    if (!canvas) return { x: 0, y: 0 };
    const rect = canvas.getBoundingClientRect();
    return {
      x: ((event.clientX - rect.left) / rect.width) * canvas.width,
      y: ((event.clientY - rect.top) / rect.height) * canvas.height,
    };
  };

  const handlePointerDown = (event) => {
    if (disabled) return;
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext("2d");
    if (!ctx) return;

    const strokeColor = window.getComputedStyle(canvas).color || "currentColor";
    ctx.strokeStyle = strokeColor;
    ctx.lineWidth = 2.4;
    ctx.lineCap = "round";
    ctx.lineJoin = "round";

    const { x, y } = getCoords(event);
    ctx.beginPath();
    ctx.moveTo(x, y);
    drawingRef.current = true;
    event.currentTarget.setPointerCapture?.(event.pointerId);
  };

  const handlePointerMove = (event) => {
    if (!drawingRef.current || disabled) return;
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext("2d");
    if (!canvas || !ctx) return;

    const { x, y } = getCoords(event);
    ctx.lineTo(x, y);
    ctx.stroke();
    setHasDrawn(true);
  };

  const finishStroke = () => {
    if (!drawingRef.current) return;
    drawingRef.current = false;
    const canvas = canvasRef.current;
    if (canvas && onChange) {
      onChange(canvas.toDataURL("image/png"));
    }
  };

  const handleClear = () => {
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext("2d");
    if (canvas && ctx) {
      ctx.clearRect(0, 0, canvas.width, canvas.height);
    }
    setHasDrawn(false);
    onChange?.("");
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "6px" }}>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
        <span className="log-field-label">{label}</span>
        <button
          type="button"
          className="log-btn log-btn-sm"
          onClick={handleClear}
          disabled={disabled || !hasStroke}
        >
          <FaEraser aria-hidden="true" /> Clear
        </button>
      </div>

      <div className="log-signature-wrap">
        <canvas
          ref={canvasRef}
          width={480}
          height={150}
          className="log-signature-canvas"
          aria-label={label}
          onPointerDown={handlePointerDown}
          onPointerMove={handlePointerMove}
          onPointerUp={finishStroke}
          onPointerLeave={finishStroke}
        />
        {!hasStroke && (
          <div className="log-signature-placeholder">Sign inside this box</div>
        )}
      </div>
    </div>
  );
}

export default SignaturePad;
