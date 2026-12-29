import { FC, useState } from "react";
import { stageRenderClass } from "../../helpers/class-platforms";
import "../class-stage/class-stage.css";
import "./character-silhouette.css";

interface CharacterSilhouetteProps {
  src: string | undefined; // Blizzard's picture of the character
  name: string;
  raceName: string | undefined;
  neutral?: boolean; // a figure of no race or gender stands in for a missing picture. Without it nothing is shown
}

/** The character as one dark shape in front of pale mist, with nothing of their gear to be seen. */
const CharacterSilhouette: FC<CharacterSilhouetteProps> = ({ src, name, raceName, neutral }) => {
  const [loaded, setLoaded] = useState<string>();
  const [failed, setFailed] = useState<string>();
  const missing = src === undefined || failed === src;
  if (missing && !neutral) {
    return null;
  }
  let imageClass = "silhouette-image";
  if (loaded === src) {
    imageClass = "silhouette-image silhouette-loaded";
  }
  return (
    <div className="class-stage silhouette">
      <div className="silhouette-mist" />
      <div className="silhouette-snow" />
      {/* One color for the whole picture. Spell effects are see-through and gear isn't, so only solid pixels are kept;
          the blur and the second cut then smooth the outline and drop specks */}
      <svg width="0" height="0" className="absolute" aria-hidden="true">
        <filter id="silhouette-cut" colorInterpolationFilters="sRGB">
          <feColorMatrix values="0 0 0 0 0.055  0 0 0 0 0.071  0 0 0 0 0.09  0 0 0 255 -254" />
          <feGaussianBlur stdDeviation="1.5" />
          <feColorMatrix values="0 0 0 0 0.055  0 0 0 0 0.071  0 0 0 0 0.09  0 0 0 3 -0.95" />
        </filter>
      </svg>
      {!missing && (
        <div className="stage-figure">
          <div className={stageRenderClass(raceName)}>
            <img className={imageClass} src={src} alt={`Silhouette of ${name}`} onLoad={() => setLoaded(src)} onError={() => setFailed(src)} />
          </div>
        </div>
      )}
      {missing && (
        <svg className="silhouette-neutral" viewBox="0 0 220 450" preserveAspectRatio="none" role="img" aria-label="Silhouette of a hooded figure">
          <path d="M113 3C94 6 79 26 74 50C70 68 70 81 65 91C57 102 42 107 35 122C25 146 28 186 26 222C23 270 21 330 12 381C8 405 4 422 6 432C16 441 27 435 37 440C49 446 59 439 71 442C83 446 94 441 106 444C119 448 130 441 142 443C154 446 165 439 177 441C189 442 204 440 213 431C215 420 211 402 207 380C198 330 197 270 194 224C192 188 196 148 186 124C179 108 164 103 156 92C150 82 151 69 147 52C142 30 129 13 113 3Z" />
        </svg>
      )}
      <div className="silhouette-drift" />
    </div>
  );
};

export default CharacterSilhouette;
