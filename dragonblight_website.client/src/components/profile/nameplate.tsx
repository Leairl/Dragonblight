import { CSSProperties, FC, ReactNode } from "react";
import { Heading, Skeleton } from "@radix-ui/themes";
import { EyeOpenIcon } from "@radix-ui/react-icons";
import "./nameplate.css";

interface NameplateProps {
  name: string;
  afterName?: ReactNode; // the former-names menu
  color: string | undefined; // the class color
  guild: ReactNode;
  level: number | undefined;
  itemLevel?: number | undefined; // only Forever shows it here
  views?: number | undefined; // how often the profile has been opened
  icons: string[]; // class, spec, race and faction
  children?: ReactNode; // achievements, badges and buttons, on the right
}

/** The character's name and guild, centered over the scene, with the level and icons on the left and the achievements on the right. */
const Nameplate: FC<NameplateProps> = (props) => {
  return (
    <div className="nameplate" style={{ "--name-length": props.name.length } as CSSProperties}>
      <div className="nameplate-level">
        {props.level != null && <span>Level {props.level}</span>}
        {props.itemLevel != null && props.itemLevel > 0 && <span>Item Level {props.itemLevel}</span>}
        {props.views != null && (
          <span className="nameplate-views" title="Profile views">
            <EyeOpenIcon width={14} height={14} aria-hidden />
            {props.views.toLocaleString()}
            <span className="sr-only"> profile views</span>
          </span>
        )}
      </div>
      <div className="nameplate-side nameplate-icons">
        {props.icons.map((icon) => (
          <img
            key={icon}
            className="nameplate-icon"
            src={icon}
            alt=""
            onError={(e) => {
              if (!e.currentTarget.src.endsWith("/unknown.png")) {
                e.currentTarget.src = "/unknown.png";
              }
            }}
          />
        ))}
      </div>
      <div className="nameplate-name-box">
        <Heading as="h2" className="nameplate-name" style={{ color: props.color }}>
          {props.name}
        </Heading>
        {props.afterName}
      </div>
      <div className="nameplate-side nameplate-extras">{props.children}</div>
      <div className="nameplate-guild">{props.guild}</div>
    </div>
  );
};

/** Its shape while the character loads. */
export function NameplateSkeleton() {
  return (
    <div className="nameplate">
      <div className="nameplate-side nameplate-icons">
        {[0, 1, 2, 3].map((i) => <Skeleton key={i} width="32px" height="32px" />)}
      </div>
      <div className="nameplate-name-box"><Skeleton width="280px" height="26px" maxWidth="50vw" /></div>
      <div className="nameplate-guild"><Skeleton width="200px" height="14px" /></div>
    </div>
  );
}

export default Nameplate;
