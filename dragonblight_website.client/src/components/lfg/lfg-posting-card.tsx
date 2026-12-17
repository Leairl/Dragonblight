import { CSSProperties, MouseEvent, ReactNode, useLayoutEffect, useMemo, useRef, useState } from "react";
import { Popover, Tooltip } from "@radix-ui/themes";
import { CheckIcon, CopyIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { ANY_HEALER, ANY_DPS, bracketLabel, classColor, compLabel, regionLabel, slotLabel, sortComps, timeAgo } from "./lfg-helpers";

//"active" counts as now for this long after the poster was last seen on the site
const ONLINE_MINUTES = 60;

//one posting as a card on the board: the character, its ratings in both brackets, who they want to play with, their
//note, and the BattleTag to copy. Clicking the card opens the player card (onOpen).
export default function LfgPostingCard({ posting, catalog, actions, onOpen }: {
  posting: Dragonblight.LfgPostingDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  actions?: ReactNode;
  onOpen?: () => void;
}) {
  const c = posting.character;
  const color = classColor(catalog, c.className);
  const style = { "--class-color": color } as CSSProperties;
  let className = "lfg-card";
  if (onOpen) {
    className += " lfg-card-open";
  }

  return (
    <article className={className} style={style} onClick={() => onOpen?.()}>
      <header className="flex items-start gap-3">
        <img className="lfg-spec-icon" src={specIcon(c.className, posting.spec)} alt="" loading="lazy"
          onError={(e) => { e.currentTarget.src = classIcon(c.className); }} />
        <div className="min-w-0 flex-1">
          <div className="flex items-center gap-2 min-w-0">
            <PlayerName posting={posting} color={color} onOpen={onOpen} />
            <RegionMark region={c.region} />
            {posting.example && <span className="lfg-example-tag">Example</span>}
          </div>
          <div className="text-[13px] text-white/55 truncate">
            {c.level} {posting.spec} {c.className} · {c.realmName}
          </div>
        </div>
      </header>

      <RatingPills posting={posting} />

      <div className="lfg-card-body">
        <div className="flex items-center gap-2 min-w-0">
          <span className="lfg-bracket">{bracketLabel(posting.bracket)}</span>
          <span className="text-xs text-white/45 flex-none">Looking for</span>
          <div className="min-w-0 flex-1">
            <Partners posting={posting} catalog={catalog} />
          </div>
        </div>
        {posting.note && <p className="mt-2 text-[13px] text-white/65 line-clamp-2" title={posting.note}>{posting.note}</p>}
      </div>

      <footer className="lfg-card-footer">
        <div className="min-w-0 text-xs text-white/45 leading-snug">
          {!posting.example && <div>Posted {timeAgo(posting.createdAt)}</div>}
          <ActiveLabel at={posting.lastActiveAt} />
        </div>
        <div className="flex items-center gap-2" onClick={stop}>
          {actions}
          {!actions && !posting.example && <CopyBattleTag battleTag={posting.battleTag} />}
        </div>
      </footer>
    </article>
  );
}

function stop(e: MouseEvent) {
  e.stopPropagation();
}

//the name opens the player card when the board has one, so keyboards can reach it too
function PlayerName({ posting, color, onOpen }: { posting: Dragonblight.LfgPostingDto; color: string; onOpen?: () => void }) {
  const name = posting.character.name;
  if (!onOpen) {
    return <span className="font-semibold text-[17px] truncate" style={{ color }}>{name}</span>;
  }
  return (
    <button type="button" className="font-semibold text-[17px] truncate hover:underline text-left" style={{ color }}
      onClick={(e) => { e.stopPropagation(); onOpen(); }} title="Open the player card">
      {name}
    </button>
  );
}

//"2v2: 2450 CR / 2820 XP" for both brackets; the posting's own bracket is the lit one
export function RatingPills({ posting }: { posting: Dragonblight.LfgPostingDto }) {
  const c = posting.character;
  const twos = posting.bracket === Dragonblight.LfgBracket.TwoVsTwo;
  return (
    <div className="flex flex-wrap gap-1.5">
      <RatingPill label="2v2" current={c.rating2v2} best={c.best2v2} lit={twos} />
      <RatingPill label="3v3" current={c.rating3v3} best={c.best3v3} lit={!twos} />
    </div>
  );
}

function RatingPill({ label, current, best, lit }: { label: string; current: number; best: number; lit: boolean }) {
  let className = "lfg-pill";
  if (lit) {
    className += " lit";
  }
  if (!current && !best) {
    return <span className={className}>{label}: <span className="text-white/45">unrated</span></span>;
  }
  let currentText = "–";
  if (current) {
    currentText = String(current);
  }
  let bestText = "–";
  if (best) {
    bestText = String(best);
  }
  return (
    <span className={className} title="CR: this season's rating · XP: the highest any of their characters of this class reached">
      {label}: <b>{currentText}</b> CR / <b>{bestText}</b> XP
    </span>
  );
}

//when the poster was last on the site: a green dot within the last hour
export function ActiveLabel({ at }: { at: Date | string | undefined }) {
  if (!at) {
    return null;
  }
  if (minutesSince(at) < ONLINE_MINUTES) {
    return <div className="flex items-center gap-1.5 text-emerald-400/90"><span className="lfg-online-dot" />Active {timeAgo(at)}</div>;
  }
  return <div>Active {timeAgo(at)}</div>;
}

function minutesSince(at: Date | string): number {
  return (Date.now() - new Date(at).getTime()) / 60000;
}

//the poster's BattleTag to copy; signed-out visitors don't get it
export function CopyBattleTag({ battleTag, full }: { battleTag: string; full?: boolean }) {
  const [copied, setCopied] = useState(false);
  if (!battleTag) {
    return <span className="text-xs text-white/40 whitespace-nowrap">Sign in to see the BattleTag</span>;
  }
  let label = "Copy BattleTag";
  if (full) {
    label = `Copy BattleTag: ${battleTag}`;
  }
  let copyClass = "lfg-copy";
  if (full) {
    copyClass += " primary";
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
    <Tooltip content={battleTag}>
      <button type="button" className={copyClass} onClick={copy}>{icon}{label}</button>
    </Tooltip>
  );
}

//the region's flag beside the character's name; regions without a flag image get their letters
export function RegionMark({ region }: { region: string }) {
  if (region === "us" || region === "eu") {
    return <img src={`/Regions/${region}.svg`} alt={regionLabel(region)} title={regionLabel(region)} className="lfg-flag" />;
  }
  return <span className="lfg-region-tag">{regionLabel(region)}</span>;
}

//one player slot of a composition: the spec's icon, or a plain tile for "any healer" / "any DPS"
export function SlotIcon({ catalog, slot }: { catalog: Dragonblight.LfgCatalogDto | null; slot: string }) {
  if (slot === ANY_HEALER) {
    return <span className="lfg-slot lfg-slot-any lfg-slot-healer" title="Any healer">+</span>;
  }
  if (slot === ANY_DPS) {
    return <span className="lfg-slot lfg-slot-any lfg-slot-dps" title="Any DPS">+</span>;
  }
  const [cls, spec] = slot.split(":");
  const style = { "--slot-color": classColor(catalog, cls) } as CSSProperties;
  return (
    <img className="lfg-slot" style={style} src={specIcon(cls, spec)} alt={slotLabel(slot)} title={slotLabel(slot)} loading="lazy"
      onError={(e) => { e.currentTarget.src = classIcon(cls); }} />
  );
}

//one composition as a chip of icons
export function CompChip({ catalog, comp }: { catalog: Dragonblight.LfgCatalogDto | null; comp: string[] }) {
  return (
    <span className="lfg-comp" title={compLabel(comp)}>
      {comp.map((slot, i) => <SlotIcon key={`${slot}-${i}`} catalog={catalog} slot={slot} />)}
    </span>
  );
}

const CHIP_GAP = 6;
//room kept for the "+N more" button when not every composition fits
const MORE_WIDTH = 72;

//the compositions as icon chips, sorted, on one line; the ones that don't fit open in a popup from "+N more"
function Partners({ posting, catalog }: { posting: Dragonblight.LfgPostingDto; catalog: Dragonblight.LfgCatalogDto | null }) {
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
  let moreLabel = `+${hidden} more`;
  if (fit === 0) {
    moreLabel = `${comps.length} comps`;
  }

  return (
    <div className="relative">
      <div ref={measureRef} aria-hidden className="invisible absolute inset-x-0 top-0 flex overflow-hidden" style={{ gap: CHIP_GAP }}>
        {comps.map((comp) => <CompChip key={comp.join("+")} catalog={catalog} comp={comp} />)}
      </div>
      <div className="flex items-center" style={{ gap: CHIP_GAP }}>
        {comps.slice(0, fit).map((comp) => <CompChip key={comp.join("+")} catalog={catalog} comp={comp} />)}
        {hidden > 0 && <AllComps posting={posting} comps={comps} catalog={catalog} label={moreLabel} />}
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
        <button type="button" className="lfg-more" onClick={stop}>{label}</button>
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
