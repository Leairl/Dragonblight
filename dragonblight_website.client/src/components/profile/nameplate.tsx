import { CSSProperties, FC, ReactNode, useEffect, useRef } from "react";
import { Heading, Skeleton } from "@radix-ui/themes";
import "./nameplate.css";

interface NameplateProps {
  name: string;
  afterName?: ReactNode; // the former-names menu
  color: string | undefined; // the class color
  guild: ReactNode;
  level: number | undefined;
  itemLevel?: number | undefined; // only Forever shows it here
  icons: string[]; // class, spec, race and faction
  children?: ReactNode; // achievements, badges and buttons, on the right
}

//the stat cards beside the gear start level with its first slot, so they need the nameplate's height (profile.css)
function useNameplateHeight() {
  const plate = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const page = plate.current?.closest<HTMLElement>(".profile-page");
    if (plate.current == null || page == null) {
      return;
    }
    const observer = new ResizeObserver(([entry]) => {
      page.style.setProperty("--nameplate-height", `${entry.contentRect.height}px`);
    });
    observer.observe(plate.current);
    return () => observer.disconnect();
  }, []);

  return plate;
}

/** The character's name and guild, centered over the scene, with the level and icons on the left and the achievements on the right. */
const Nameplate: FC<NameplateProps> = (props) => {
  const plate = useNameplateHeight();

  return (
    <div className="nameplate" ref={plate} style={{ "--name-length": props.name.length } as CSSProperties}>
      <div className="nameplate-level">
        {props.level != null && <span>Level {props.level}</span>}
        {props.itemLevel != null && props.itemLevel > 0 && <span>Item Level {props.itemLevel}</span>}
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
  const plate = useNameplateHeight();

  return (
    <div className="nameplate" ref={plate}>
      <div className="nameplate-side nameplate-icons">
        {[0, 1, 2, 3].map((i) => <Skeleton key={i} width="32px" height="32px" />)}
      </div>
      <div className="nameplate-name-box"><Skeleton width="280px" height="26px" maxWidth="50vw" /></div>
      <div className="nameplate-guild"><Skeleton width="200px" height="14px" /></div>
    </div>
  );
}

export default Nameplate;
