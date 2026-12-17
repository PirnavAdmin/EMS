/**
 * Builds a valid single-page PDF 1.4 Blob client-side strictly as an offline mock fallback
 * when backend PDF endpoints (/lr-pdf, /documents/lr/{id}, /documents/trip-sheet/{id})
 * are unreachable or return 404/5xx.
 *
 * @param {{ title: string, lines?: string[] }} options
 * @returns {Blob}
 */
export function buildClientPdfBlob({ title = "LOGISTICS DOCUMENT", lines = [] }) {
  const safeText = (val) => String(val ?? "").replace(/[()\\]/g, "\\$&");
  const allLines = [safeText(title), ...lines.map(safeText)];

  const streamContent = [
    "BT",
    "/F1 12 Tf",
    "50 750 Td",
    ...allLines.map((line, i) => (i === 0 ? `(${line}) Tj` : `0 -22 Td (${line}) Tj`)),
    "ET",
  ].join("\n");

  const obj1 = "1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n";
  const obj2 = "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n";
  const obj3 =
    "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >> endobj\n";
  const obj4 = "4 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> endobj\n";
  const obj5 = `5 0 obj << /Length ${streamContent.length} >> stream\n${streamContent}\nendstream endobj\n`;

  const header = "%PDF-1.4\n";
  const body = obj1 + obj2 + obj3 + obj4 + obj5;
  const pdfString = `${header}${body}xref\n0 6\n0000000000 65535 f \ntrailer << /Size 6 /Root 1 0 R >>\nstartxref\n${header.length + body.length}\n%%EOF`;

  return new Blob([pdfString], { type: "application/pdf" });
}

