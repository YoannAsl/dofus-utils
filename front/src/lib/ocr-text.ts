export interface OcrWord {
  text: string;
  box?: { x: number; y: number; width: number; height: number } | null;
}

export interface OcrLine {
  text: string;
  words: OcrWord[];
}

const OCR_TEXT_PATH = "/api/ocr/text";
const UPSCALE_BELOW_WIDTH = 2400;

export async function readOcrLines(image: Blob): Promise<OcrLine[]> {
  let response: Response;
  try {
    response = await fetch(OCR_TEXT_PATH, { method: "POST", headers: { "Content-Type": image.type || "image/png" }, body: image });
  } catch {
    throw new Error("serveur OCR indisponible ; relance start.ps1");
  }
  if (response.status === 404) throw new Error("serveur OCR obsolète ; arrête-le puis relance start.ps1");
  const payload = (await response.json().catch(() => null)) as { lines?: OcrLine[]; error?: string } | null;
  if (!response.ok || !payload) throw new Error(payload?.error || `erreur HTTP ${response.status}`);
  return payload.lines ?? [];
}

export async function upscaledForOcr(file: Blob, factor = 2): Promise<Blob> {
  try {
    const bitmap = await createImageBitmap(file);
    if (bitmap.width >= UPSCALE_BELOW_WIDTH) return file;
    const canvas = document.createElement("canvas");
    canvas.width = bitmap.width * factor;
    canvas.height = bitmap.height * factor;
    const context = canvas.getContext("2d");
    if (!context) return file;
    context.imageSmoothingQuality = "high";
    context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    return await new Promise((resolve) => canvas.toBlob((blob) => resolve(blob ?? file), "image/png"));
  } catch {
    return file;
  }
}
