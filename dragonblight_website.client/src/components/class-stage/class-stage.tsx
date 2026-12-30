import { CSSProperties, FC, useState } from "react";
import "./class-stage.css";
import { classPlatform, stageRenderClass } from "../../helpers/class-platforms";
import { ClassColor } from "../../helpers/classColorHelper";
import { smallRender } from "../../helpers/character-render";
import LoadingSpinner from "../loading-spinner/loading-spinner";

interface ClassStageProps {
  className: string | undefined; // the character's class, e.g. "Death Knight"
  raceName: string | undefined;
  render: string | undefined; // the character's picture. Left out while the 3D model stands here instead
  loading?: boolean; // the character is still on its way
  figureLoading?: boolean; // the character is here, but not yet the address of their picture, or their model
}

/** The class's platform, set in the artwork's snow, with the character standing on it behind the gear. The card needs `stage-card`. */
const ClassStage: FC<ClassStageProps> = ({ className, raceName, render, loading, figureLoading }) => {
  //the picture that has arrived, or that can't be had
  const [settled, setSettled] = useState<string>();
  const platform = classPlatform(className);
  const pictureComing = figureLoading || (render !== undefined && render !== "" && render !== settled);
  let spinner = null;
  if (loading) {
    spinner = <div className="stage-spinner" role="status" aria-label="Loading character"><LoadingSpinner charClass={className} /></div>;
  } else if (pictureComing) {
    spinner = <div className="stage-spinner stage-spinner-picture" aria-hidden="true"><LoadingSpinner charClass={className} /></div>;
  }
  return (
    <>
      {spinner}
      <div className="class-stage" aria-hidden="true">
        {platform && (
          //the 3D viewer moves and scales this layer to follow its camera (plantModel)
          <div
            className="stage-platform-layer"
            style={{
              "--surface": platform.surface,
              "--platform-scale": platform.scale,
              "--base": platform.base ?? "6%",
              "--rise": platform.rise ?? "34%",
              "--class-light": ClassColor.get(className ?? ""),
            } as CSSProperties}
          >
            <div className="stage-shadow" />
            <div className="stage-light" />
            <img className="stage-platform" src={platform.src} alt="" />
            <div className="stage-mist" />
            <div className="stage-feet" />
          </div>
        )}
        {render && (
          <div className="stage-figure">
            <div className={stageRenderClass(raceName)}>
              <img
                key={render}
                src={smallRender(render)}
                alt=""
                onLoad={() => setSettled(render)}
                onError={(e) => {
                  //Blizzard's own picture, if ours can't be had
                  if (e.currentTarget.src !== render) {
                    e.currentTarget.src = render;
                  } else {
                    setSettled(render);
                  }
                }}
              />
            </div>
          </div>
        )}
      </div>
    </>
  );
};

export default ClassStage;
