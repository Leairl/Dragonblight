type Gl = WebGLRenderingContext | WebGL2RenderingContext;

/**
 * Wowhead's viewer expects a solid background behind the model. On a see-through canvas its glows would
 * get a black backing, because they make the canvas opaque wherever they are drawn. This keeps glows as
 * pure light: they brighten what's behind the canvas and cover nothing.
 */
function fixBlending(gl: Gl) {
  const separate = gl.blendFuncSeparate.bind(gl);

  function blend(source: number, target: number) {
    if (target === gl.ONE_MINUS_SRC_ALPHA) {
      separate(source, target, gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
      return;
    }
    if (source === gl.ONE && target === gl.ZERO) {
      separate(source, target, gl.ONE, gl.ONE);
      return;
    }
    //added light and tints leave the canvas as see-through as it was
    separate(source, target, gl.ZERO, gl.ONE);
  }

  gl.blendFunc = blend;
  gl.blendFuncSeparate = blend;
}

let installed = false;

/** Applies to the viewer's own canvases only, told apart by the settings it asks for. */
export function installViewerBlending() {
  if (installed) {
    return;
  }
  installed = true;
  const prototype = HTMLCanvasElement.prototype;
  const original = prototype.getContext as (this: HTMLCanvasElement, type: string, options?: unknown) => RenderingContext | null;
  prototype.getContext = function (this: HTMLCanvasElement, type: string, options?: unknown) {
    const wanted = options as WebGLContextAttributes | undefined;
    if (!type.includes("webgl") || wanted?.premultipliedAlpha !== false || !this.closest("#model3d")) {
      return original.call(this, type, options);
    }
    const context = original.call(this, type, { ...wanted, premultipliedAlpha: true });
    if (context != null) {
      fixBlending(context as Gl);
    }
    return context;
  } as typeof prototype.getContext;
}
