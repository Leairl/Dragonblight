import { CSSProperties, FC } from "react";
import "./class-stage.css";
import { classPlatform } from "../../helpers/class-platforms";
import { ClassColor } from "../../helpers/classColorHelper";

interface ClassStageProps {
  className: string | undefined; // the character's class, e.g. "Death Knight"
  raceName: string | undefined;
  render: string | undefined; // the character's picture. Left out while the 3D model stands here instead
}

/** The class's platform, set in the artwork's snow, with the character standing on it behind the gear. The card needs `stage-card`. */
const ClassStage: FC<ClassStageProps> = ({ className, raceName, render }) => {
  const platform = classPlatform(className);
  //Tauren have the largest models, which run off the card at the size other races are drawn
  let renderClass = "stage-render";
  if (raceName === "Tauren" || raceName === "Highmountain Tauren") {
    renderClass = "stage-render stage-render-tauren";
  }
  return (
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
          <div className={renderClass}>
            <img className="stage-render-muted" src={render} alt="" />
            <img className="stage-render-color" src={render} alt="" />
          </div>
        </div>
      )}
    </div>
  );
};

export default ClassStage;
