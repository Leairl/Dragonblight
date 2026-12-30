import { CSSProperties, FC, ReactNode, useState } from "react";
import { Heading, Skeleton } from "@radix-ui/themes";
import { EyeOpenIcon } from "@radix-ui/react-icons";
import "./portrait.css";

interface PortraitProps {
  name: string;
  realm: string | undefined; // or Forever's ruleset
  afterName?: ReactNode; // the former-names menu
  color: string | undefined; // the class color
  guild: ReactNode;
  level: number | undefined;
  itemLevel?: number | undefined; // only Forever shows it here
  views?: number | undefined; // how often the profile has been opened
  icons: string[]; // class, spec, race and faction, those that are known
  picture: string | undefined; // Blizzard's main render, whose address the face's follows from; "" when there is none
  message?: string; // why a refresh didn't happen
  awards?: ReactNode; // achievements and badges, right after the name
  awardCount: number; // a long name leaves them their room
  children?: ReactNode; // buttons, on the right
}

/** The character's face at Blizzard, or their class while there is none. */
function Face({ picture, classIcon }: { picture: string | undefined; classIcon: string | undefined }) {
  const [failed, setFailed] = useState<string>();
  if (picture === undefined) {
    return <Skeleton className="portrait-face" />;
  }
  let src = classIcon ?? "/unknown.png";
  if (picture && picture !== failed) {
    src = picture.replace("-main-raw.png", "-avatar.jpg");
  }
  return <img className="portrait-face" src={src} alt="" onError={() => setFailed(picture)} />;
}

/** The name row of a character page, above its tabs, so that each tab starts level with the stats. */
const Portrait: FC<PortraitProps> = (props) => {
  return (
    <div className="portrait" style={{ "--name-length": props.name.length, "--full-length": `${props.name} - ${props.realm}`.length, "--awards": props.awardCount } as CSSProperties}>
      <Face picture={props.picture} classIcon={props.icons[0]} />
      <div className="portrait-main">
        <div className="portrait-name-box">
          <Heading as="h2" className="portrait-name" style={{ color: props.color }}>
            {props.name}
            {props.realm && <span className="portrait-name-realm"> - {props.realm}</span>}
          </Heading>
          {props.afterName}
          <div className="portrait-awards">{props.awards}</div>
        </div>
        <div className="portrait-details">
          {props.realm && <span className="portrait-realm">{props.realm}</span>}
          {props.guild && <span className="portrait-guild">{props.guild}</span>}
          {props.level != null && <span className="portrait-level">Level {props.level}</span>}
          {props.itemLevel != null && props.itemLevel > 0 && <span className="portrait-item-level">Item Level {props.itemLevel}</span>}
          <span className="portrait-icons">
            {props.icons.map((icon) => (
              <img
                key={icon}
                src={icon}
                alt=""
                onError={(e) => {
                  if (!e.currentTarget.src.endsWith("/unknown.png")) {
                    e.currentTarget.src = "/unknown.png";
                  }
                }}
              />
            ))}
          </span>
          {props.views != null && (
            <span className="portrait-views" title="Profile views">
              <EyeOpenIcon width={14} height={14} aria-hidden />
              {props.views.toLocaleString()}
              <span className="sr-only"> profile views</span>
            </span>
          )}
          {props.message && <span className="portrait-message" role="status">{props.message}</span>}
        </div>
      </div>
      {props.children && <div className="portrait-buttons">{props.children}</div>}
    </div>
  );
};

/** Its shape while the character loads. */
export function PortraitSkeleton() {
  return (
    <div className="portrait">
      <Skeleton className="portrait-face" />
      <div className="portrait-main">
        <div className="portrait-name-box"><Skeleton width="240px" height="18px" maxWidth="100%" /></div>
        <div className="portrait-details"><Skeleton width="320px" height="14px" maxWidth="100%" /></div>
      </div>
    </div>
  );
}

export default Portrait;
