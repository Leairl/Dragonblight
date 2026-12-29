import { FC } from "react";
import { Button } from "@radix-ui/themes";
import { ReloadIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { realmDisplayName } from "../../helpers/realmNameHelper";
import DeveloperBadge from "./developer-badge";
import HiddenLabel from "./hidden-label";
import Nameplate from "./nameplate";
import "../forever/forever-character.css"; // the Refresh button

interface HiddenNameplateProps {
  character: Dragonblight.HiddenProfile;
  server: string;
  refreshing: boolean;
  refreshMessage: string;
  onRefresh: () => void;
}

//only what is known gets an icon
function knownIcons(c: Dragonblight.HiddenProfile): string[] {
  const icons: string[] = [];
  const className = c.className?.toLowerCase();
  if (className) {
    icons.push(`/ProfileClassIcons/${className.replace(" ", "")}.png`);
    if (c.specName) {
      icons.push(`/Specs/${c.specName.toLowerCase()}_${className}.png`);
    }
  }
  if (c.race && c.gender) {
    let gender = "m";
    if (c.gender === "Female") {
      gender = "f";
    }
    icons.push(`/RaceIcons/${c.race.toLowerCase().replace(" ", "")}-${gender}.png`);
  }
  if (c.faction) {
    icons.push(`/ProfileFactions/${c.faction}.png`);
  }
  return icons;
}

function LastSeen({ at }: { at: Date }) {
  const seen = new Date(at);
  const format: Intl.DateTimeFormatOptions = { month: "short", day: "numeric" };
  if (seen.getFullYear() !== new Date().getFullYear()) {
    format.year = "numeric";
  }
  return (
    <time className="hidden-seen" dateTime={seen.toISOString()} title={seen.toLocaleString()}>
      Last seen {seen.toLocaleDateString("en-US", format)}
    </time>
  );
}

/** The header of a character whose player hides their profile, with only what is known. */
const HiddenNameplate: FC<HiddenNameplateProps> = (props) => {
  const c = props.character;
  const realm = c.realm ?? realmDisplayName(c.realmSlug ?? props.server);
  const known = [c.specName, c.className, c.race, c.faction].filter(Boolean).join(", ");
  let reloadIconClass = "";
  if (props.refreshing) {
    reloadIconClass = "animate-spin";
  }
  return (
    <div className="forever-header w-full">
      <Nameplate
        name={`${c.name} - ${realm}`}
        color={ClassColor.get(c.className ?? "")}
        guild={<HiddenLabel text="Profile hidden" />}
        level={c.level}
        icons={knownIcons(c)}
      >
        {known && <span className="sr-only">{known}</span>}
        {c.isDeveloper && <DeveloperBadge />}
        {c.lastSeen && <LastSeen at={c.lastSeen} />}
        <Button variant="soft" color="gray" size="1" className="forever-refresh" disabled={props.refreshing} onClick={props.onRefresh}>
          <ReloadIcon className={reloadIconClass} aria-hidden /> Refresh
        </Button>
      </Nameplate>
      {props.refreshMessage && <div className="hidden-refresh-message" role="status">{props.refreshMessage}</div>}
    </div>
  );
};

export default HiddenNameplate;
