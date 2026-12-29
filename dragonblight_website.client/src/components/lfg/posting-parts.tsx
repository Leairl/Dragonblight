import { CSSProperties, MouseEvent, useLayoutEffect, useMemo, useRef, useState } from "react";
import { Popover } from "@radix-ui/themes";
import { CheckIcon, CopyIcon } from "@radix-ui/react-icons";
import AnyRoleIcon from "./any-role-icon";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { ANY_HEALER, ANY_DPS, bracketLabel, classColor, compLabel, regionLabel, slotLabel, sortComps, timeAgo } from "./lfg-helpers";

//"active" counts as now for this long after the poster was last seen on the site
const ONLINE_MINUTES = 60;

function stop(e: MouseEvent) {
  e.stopPropagation();
}

//when the poster was last on the site: a green dot within the last hour
export function ActiveLabel({ at }: { at: Date | string | undefined }) {
  if (!at) {
    return null;
  }
  let className = "lfg-active";
  if (minutesSince(at) < ONLINE_MINUTES) {
    className += " on";
  }
  return <span className={className}>{timeAgo(at)}</span>;
}

function minutesSince(at: Date | string): number {
  return (Date.now() - new Date(at).getTime()) / 60000;
}

//copies a BattleTag. short: "Copy", for the board's rows; primary: the main button of its panel
export function CopyBattleTag({ battleTag, short, primary }: { battleTag: string; short?: boolean; primary?: boolean }) {
  const [copied, setCopied] = useState(false);
  let label = battleTag;
  if (short) {
    label = "Copy";
  }
  let className = "lfg-button lfg-copy";
  if (primary) {
    className += " primary";
  }
  let icon = <CopyIcon aria-hidden />;
  if (copied) {
    label = "Copied";
    icon = <CheckIcon aria-hidden />;
  }
  function copy(e: MouseEvent) {
    e.stopPropagation();
    navigator.clipboard?.writeText(battleTag).then(() => {
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    }).catch(() => setCopied(false));
  }
  return (
    <button type="button" className={className} title={battleTag} aria-label={`Copy BattleTag ${battleTag}`} onClick={copy}>
      {icon}<span>{label}</span>
    </button>
  );
}

//the region's flag beside the character's name; regions without a flag image get their letters
export function RegionMark({ region }: { region: string }) {
  if (region === "us" || region === "eu") {
    return <img src={`/Regions/${region}.svg`} alt={regionLabel(region)} title={regionLabel(region)} className="lfg-flag" />;
  }
  return <span className="lfg-region-tag">{regionLabel(region)}</span>;
}

//one player slot of a composition: the spec's icon, or the role's symbol for "any healer" / "any DPS"
export function SlotIcon({ catalog, slot }: { catalog: Dragonblight.LfgCatalogDto | null; slot: string }) {
  if (slot === ANY_HEALER) {
    return <AnyRoleIcon kind="healer" />;
  }
  if (slot === ANY_DPS) {
    return <AnyRoleIcon kind="dps" />;
  }
  const [cls, spec] = slot.split(":");
  const style = { "--slot-color": classColor(catalog, cls) } as CSSProperties;
  return (
    <img className="lfg-slot" style={style} src={specIcon(cls, spec)} alt={slotLabel(slot)} title={slotLabel(slot)} loading="lazy"
      onError={(e) => { e.currentTarget.src = classIcon(cls); }} />
  );
}

//one composition: its icons side by side
export function CompChip({ catalog, comp }: { catalog: Dragonblight.LfgCatalogDto | null; comp: string[] }) {
  return (
    <span className="lfg-comp" title={compLabel(comp)}>
      {comp.map((slot, i) => <SlotIcon key={`${slot}-${i}`} catalog={catalog} slot={slot} />)}
    </span>
  );
}

const CHIP_GAP = 12;
//room kept for the "+N" button when not every composition fits
const MORE_WIDTH = 34;

//the compositions as icon chips, sorted, on one line; the ones that don't fit open in a popup from "+N"
export function Partners({ posting, catalog }: { posting: Dragonblight.LfgPostingDto; catalog: Dragonblight.LfgCatalogDto | null }) {
  const comps = useMemo(() => sortComps(posting.comps), [posting.comps]);
  //an invisible copy of every chip, measured to see how many fit
  const measureRef = useRef<HTMLDivElement>(null);
  const [fit, setFit] = useState(comps.length);

  useLayoutEffect(() => {
    const box = measureRef.current;
    if (!box) {
      return;
    }
    function measure() {
      if (!box) {
        return;
      }
      const width = box.clientWidth;
      const widths = Array.from(box.children).map((chip) => (chip as HTMLElement).offsetWidth);
      let used = 0;
      let count = 0;
      for (const w of widths) {
        if (used + w > width) {
          break;
        }
        used += w + CHIP_GAP;
        count += 1;
      }
      //some are left over: make room for the button
      if (count < widths.length) {
        while (count > 0 && used + MORE_WIDTH > width) {
          count -= 1;
          used -= widths[count] + CHIP_GAP;
        }
      }
      setFit(count);
    }
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(box);
    return () => observer.disconnect();
  }, [comps]);

  const hidden = comps.length - fit;

  return (
    <div className="relative">
      <div ref={measureRef} aria-hidden className="invisible absolute inset-x-0 top-0 flex overflow-hidden" style={{ gap: CHIP_GAP }}>
        {comps.map((comp) => <CompChip key={comp.join("+")} catalog={catalog} comp={comp} />)}
      </div>
      <div className="flex items-center" style={{ gap: CHIP_GAP }}>
        {comps.slice(0, fit).map((comp) => <CompChip key={comp.join("+")} catalog={catalog} comp={comp} />)}
        {hidden > 0 && <AllComps posting={posting} comps={comps} catalog={catalog} label={`+${hidden}`} />}
      </div>
    </div>
  );
}

//the popup with every composition the player is looking for
function AllComps({ posting, comps, catalog, label }: {
  posting: Dragonblight.LfgPostingDto;
  comps: string[][];
  catalog: Dragonblight.LfgCatalogDto | null;
  label: string;
}) {
  const c = posting.character;
  return (
    <Popover.Root>
      <Popover.Trigger>
        <button type="button" className="lfg-more" aria-label={`All ${comps.length} compositions`} onClick={stop}>{label}</button>
      </Popover.Trigger>
      <Popover.Content size="1" maxWidth="360px" className="lfg-comps-popup" onClick={stop}>
        <div className="text-sm font-semibold">
          Compositions <span style={{ color: classColor(catalog, c.className) }}>{c.name}</span> is looking for
        </div>
        <div className="text-xs text-white/50 mb-2">
          {bracketLabel(posting.bracket)} · plays {posting.spec} {c.className} · {comps.length} compositions
        </div>
        <CompList catalog={catalog} comps={comps} />
      </Popover.Content>
    </Popover.Root>
  );
}

//every composition with its icons and its names
export function CompList({ catalog, comps }: { catalog: Dragonblight.LfgCatalogDto | null; comps: string[][] }) {
  return (
    <ul className="lfg-comps-list">
      {comps.map((comp) => (
        <li key={comp.join("+")} className="flex items-center gap-2">
          <CompChip catalog={catalog} comp={comp} />
          <span className="text-[13px] text-white/75 truncate">{compLabel(comp)}</span>
        </li>
      ))}
    </ul>
  );
}

//a row of plain text choices with a green line under the picked one, like the ladders' brackets
export function BracketTabs({ value, options, onChange }: {
  value: string;
  options: { value: string; label: string }[];
  onChange: (value: string) => void;
}) {
  return (
    <div className="lfg-brackets" role="group" aria-label="Bracket">
      {options.map((o) => (
        <button key={o.value} type="button" aria-pressed={o.value === value} onClick={() => onChange(o.value)}>{o.label}</button>
      ))}
    </div>
  );
}
