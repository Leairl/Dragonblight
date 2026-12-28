import { WowModelViewer } from "./wow-model-viewer/types/wow_model_viewer";

/** the parts of Wowhead's renderer this reads. Up is the second axis, and the model's feet are at 0 */
interface ViewerRenderer {
  width: number;
  height: number;
  fov: number; // vertical, in degrees
  distance: number; // before the visitor's zoom
  eye: ArrayLike<number>;
  zoom: { rateStep: number };
  onResize(width: number, height: number, aspect: number): void;
  translation: number[]; // the visitor's own panning is added here. Its second axis counts downwards
  translationFromModel: ArrayLike<number>; // centers the model, set each time the viewer measures it
}

// how tall the model is drawn: this many pixels per game yard, but never outside these heights
const PIXELS_PER_YARD = 205;
const SHORTEST = 270;
const TALLEST = 430;
// a card narrower than this draws the model smaller in proportion, to keep it off the gear names
const FULL_SIZE_CARD = 850;

/**
 * Stands the 3D model on the class platform, then keeps the platform under its feet while the visitor
 * zooms and pans. Returns the function that stops it.
 */
export function plantModel(viewer: WowModelViewer, card: HTMLElement): () => void {
  const renderer = (viewer as unknown as { renderer: ViewerRenderer }).renderer;
  const layer = card.querySelector<HTMLElement>(".stage-platform-layer");
  const canvas = card.querySelector<HTMLElement>("#model3d canvas");
  let frame = 0;
  let plantedDistance = 0;
  let plantedCenter = 0;
  let plantedHeight = 0;
  let startEye = 0;

  function eyeDistance(): number {
    return Math.hypot(renderer.eye[0], renderer.eye[1], renderer.eye[2]);
  }

  function groundLine(): number {
    return parseFloat(getComputedStyle(card).getPropertyValue("--stage-ground"));
  }

  function plant() {
    if (canvas == null) {
      return;
    }
    const focal = 1 / Math.tan((renderer.fov * Math.PI) / 360);
    const modelHeight = -2 * renderer.translationFromModel[1];
    let pixels = modelHeight * PIXELS_PER_YARD;
    pixels = Math.min(Math.max(pixels, SHORTEST), TALLEST) * Math.min(1, card.clientWidth / FULL_SIZE_CARD);
    //the viewer starts one zoom step in. The visitor's own zoom is left out, so it survives this.
    //The eye can't be used for it: right after the viewer measures the model, it is a frame behind
    const zoom = 1 / (renderer.zoom.rateStep + 1);
    const eye = (focal * modelHeight * renderer.height) / (2 * pixels);
    renderer.distance = eye / zoom;
    //how far the ground is below the canvas's middle, in pixels and then in game yards
    const canvasBox = canvas.getBoundingClientRect();
    const ground = card.getBoundingClientRect().bottom - groundLine() - (canvasBox.top + canvasBox.height / 2);
    const drop = (ground * 2 * eye) / (renderer.height * focal);
    renderer.translation[0] = -renderer.translationFromModel[0];
    renderer.translation[1] = drop + renderer.translationFromModel[1];
    startEye = eye;
    plantedDistance = renderer.distance;
    plantedCenter = renderer.translationFromModel[1];
    plantedHeight = renderer.height;
  }

  function follow() {
    frame = requestAnimationFrame(follow);
    if (renderer.eye == null || renderer.translationFromModel == null || eyeDistance() === 0 || canvas == null) {
      return;
    }
    if (renderer.translationFromModel[1] === 0) {
      return;
    }
    //the viewer keeps its first shape when the window is resized, which can cut the feet off
    const width = card.clientWidth;
    const height = card.clientHeight;
    if (Math.abs(renderer.width - width) > 2 || Math.abs(renderer.height - height) > 2) {
      renderer.onResize(width, height, width / height);
    }
    //the viewer measures the model again as its gear arrives, which undoes this
    if (renderer.distance !== plantedDistance || renderer.translationFromModel[1] !== plantedCenter
      || renderer.height !== plantedHeight) {
      plant();
      return;
    }
    if (layer == null) {
      return;
    }
    const eye = eyeDistance();
    const focal = 1 / Math.tan((renderer.fov * Math.PI) / 360);
    const perYard = (focal * renderer.height) / (2 * eye);
    const feetX = (renderer.translation[0] + renderer.translationFromModel[0]) * perYard;
    const feetY = (renderer.translation[1] - renderer.translationFromModel[1]) * perYard;
    const cardBox = card.getBoundingClientRect();
    const canvasBox = canvas.getBoundingClientRect();
    const x = canvasBox.left + canvasBox.width / 2 + feetX - (cardBox.left + cardBox.width / 2);
    const y = canvasBox.top + canvasBox.height / 2 + feetY - (cardBox.bottom - groundLine());
    layer.style.transform = `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px) scale(${(startEye / eye).toFixed(4)})`;
  }

  follow();
  return () => {
    cancelAnimationFrame(frame);
    if (layer != null) {
      layer.style.transform = "";
    }
  };
}
