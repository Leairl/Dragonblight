import { CSSProperties, useEffect, useState } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { CheckCircledIcon, Cross2Icon, ExternalLinkIcon } from "@radix-ui/react-icons";
import { Link } from "react-router";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { getFlavor } from "../../helpers/game-flavor";
import { retailTier, TitleColors } from "../../helpers/ratingTierHelper";
import { bracketLabel, classColor, compLabel, errorMessage, lfgClient, regionLabel, sortComps, timeAgo, voiceLabels } from "./lfg-helpers";
import { CompChip, CopyBattleTag } from "./lfg-posting-card";
import { RatingHistoryChart } from "../profile/profile-rating/rating-history-dialog";

//the board's player card, sliding in from the right: who they are, this season's record per bracket from Blizzard,
//the compositions they want and their note. posting is what the board already has, shown while the record loads.
export default function LfgPlayerCard({ posting, catalog, onClose }: {
  posting: Dragonblight.LfgPostingDto | null;
  catalog: Dragonblight.LfgCatalogDto | null;
  onClose: () => void;
}) {
  return (
    <Dialog.Root open={!!posting} onOpenChange={(open) => { if (!open) { onClose(); } }}>
      <Dialog.Portal>
        <Dialog.Overlay className="lfg-sheet-overlay" />
        <Dialog.Content className="lfg-sheet" aria-describedby={undefined}>
          {posting && <Card key={posting.id} posting={posting} catalog={catalog} />}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

function Card({ posting, catalog }: { posting: Dragonblight.LfgPostingDto; catalog: Dragonblight.LfgCatalogDto | null }) {
  const [player, setPlayer] = useState<Dragonblight.LfgPlayerDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  //the bracket whose rating history is open under the cards
  const [history, setHistory] = useState<string | null>(null);

  useEffect(() => {
    let live = true;
    lfgClient.player(posting.id)
      .then((p) => {
        if (live) {
          setPlayer(p);
        }
      })
      .catch((e) => {
        if (live) {
          setError(errorMessage(e));
        }
      });
    return () => {
      live = false;
    };
  }, [posting.id]);

  const shown = player?.posting ?? posting;
  const c = shown.character;
  const color = classColor(catalog, c.className);
  const comps = sortComps(shown.comps);
  let kind = "Battle.net verified";
  if (shown.example) {
    kind = "Example";
  }
  function toggleHistory(bracket: string) {
    if (history === bracket) {
      setHistory(null);
      return;
    }
    setHistory(bracket);
  }
  let recordColumns = "sm:grid-cols-2";
  if ((player?.records.length ?? 2) >= 3) {
    recordColumns = "sm:grid-cols-3";
  }

  return (
    <div className="flex flex-col" style={{ "--class-color": color } as CSSProperties}>
      <div className="lfg-sheet-top">
        <span className="flex items-center gap-1.5">
          Player profile · {kind}
          {!shown.example && <CheckCircledIcon className="text-sky-400" aria-hidden />}
        </span>
        <Dialog.Close className="lfg-icon-button" aria-label="Close"><Cross2Icon width={18} height={18} /></Dialog.Close>
      </div>

      <header className="lfg-sheet-header">
        <img className="lfg-sheet-icon" src={specIcon(c.className, shown.spec)} alt="" loading="lazy"
          onError={(e) => { e.currentTarget.src = classIcon(c.className); }} />
        <div className="min-w-0">
          <Dialog.Title className="lfg-sheet-name">{c.name}</Dialog.Title>
          <div className="text-[15px] text-white/60">
            {c.level} <span style={{ color }}>{shown.spec} {c.className}</span> · {c.realmName} ({regionLabel(c.region)})
          </div>
          <div className="mt-3 flex flex-wrap items-center gap-2">
            {shown.example && <span className="lfg-example-tag">Example</span>}
            {!shown.example && <span className="lfg-badge"><CheckCircledIcon className="text-sky-400" aria-hidden />Battle.net Verified</span>}
            <Faction faction={player?.faction} />
            {shown.lastActiveAt && <span className="lfg-badge">Last active: {timeAgo(shown.lastActiveAt)}</span>}
          </div>
        </div>
      </header>

      <div className="flex flex-wrap items-center gap-2 pb-6">
        {!shown.example && <CopyBattleTag battleTag={shown.battleTag} full />}
        <Link to={`/profile/${c.region}/${c.realmSlug}/${c.name}`} className="lfg-ghost-button">
          Armory profile <ExternalLinkIcon aria-hidden />
        </Link>
      </div>

      <section className="lfg-sheet-section">
        <h3 className="lfg-sheet-heading">Key ratings</h3>
        {error && <p className="text-sm text-red-300">{error}</p>}
        <div className={`grid gap-3 ${recordColumns}`}>
          {!player && !error && [0, 1].map((i) => <div key={i} className="lfg-record lfg-record-loading" />)}
          {player?.records.map((r) => (
            <Record key={r.bracket} record={r} lit={r.bracket === bracketLabel(shown.bracket)} icons={player.tierIcons}
              historyOpen={history === r.bracket} onHistory={() => toggleHistory(r.bracket)} />
          ))}
        </div>
        {history && (
          <div className="lfg-history">
            <div className="flex items-center justify-between gap-2 mb-1">
              <span className="text-sm font-semibold">{history} rating history</span>
              <button type="button" className="lfg-icon-button" aria-label="Close rating history" onClick={() => setHistory(null)}>
                <Cross2Icon />
              </button>
            </div>
            <RatingHistoryChart key={history} region={c.region} server={c.realmSlug} characterName={c.name} bracketType={`ARENA_${history}`} />
          </div>
        )}
      </section>

      <section className="lfg-sheet-section">
        <h3 className="lfg-sheet-heading">Looking for · {bracketLabel(shown.bracket)}</h3>
        <ul className="lfg-sheet-list">
          {comps.map((comp) => (
            <li key={comp.join("+")}>
              <CompChip catalog={catalog} comp={comp} />
              <span className="min-w-0 truncate text-sm text-white/85">{compLabel(comp)}</span>
            </li>
          ))}
        </ul>
      </section>

      <Availability posting={shown} gear={player?.gear} />
    </div>
  );
}

//voice, schedule, the note, and the character's gear from Blizzard; each shown only when there is one
function Availability({ posting, gear }: { posting: Dragonblight.LfgPostingDto; gear: Dragonblight.LfgGearDto | undefined }) {
  const items: { label: string; value: string; wide?: boolean }[] = [];
  if (posting.voice && voiceLabels[posting.voice]) {
    items.push({ label: "Voice communication", value: voiceLabels[posting.voice] });
  }
  if (posting.schedule) {
    items.push({ label: "Schedule", value: posting.schedule });
  }
  if (posting.note) {
    items.push({ label: "Notes", value: posting.note });
  }
  const gearText = gearLine(gear);
  if (gearText) {
    items.push({ label: "Equipment & stats", value: gearText });
  }
  if (items.length === 0) {
    return null;
  }
  return (
    <section className="lfg-sheet-section">
      <h3 className="lfg-sheet-heading">Availability, voice & preferences</h3>
      <dl className="lfg-sheet-facts">
        {items.map((item) => (
          <div key={item.label}>
            <dt>{item.label}</dt>
            <dd>{item.value}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

//"Item Level: 638 • Versatility: 34.8% • Mastery: 22.4% • Haste: 19.1%", highest stat first; zeros left out
function gearLine(gear: Dragonblight.LfgGearDto | undefined): string {
  if (!gear || !gear.itemLevel) {
    return "";
  }
  const stats: [string, number][] = [
    ["Crit", gear.crit], ["Haste", gear.haste], ["Mastery", gear.mastery], ["Versatility", gear.versatility],
  ];
  const parts = [`Item Level: ${gear.itemLevel}`];
  for (const [name, value] of stats.filter(([, v]) => v > 0).sort((a, b) => b[1] - a[1])) {
    parts.push(`${name}: ${value.toFixed(1)}%`);
  }
  return parts.join(" • ");
}

function Faction({ faction }: { faction: string | undefined }) {
  let name = "";
  if (faction === "ALLIANCE") {
    name = "Alliance";
  }
  if (faction === "HORDE") {
    name = "Horde";
  }
  if (!name) {
    return null;
  }
  return (
    <span className="lfg-badge">
      <img src={`/Factions/${name}.png`} alt="" className="w-3.5 h-3.5 object-contain" />{name}
    </span>
  );
}

//one bracket's card: rating, XP, the title the current rating earns (retail) with its rank icon, and this season's
//wins and losses
function Record({ record, lit, icons, historyOpen, onHistory }: {
  record: Dragonblight.LfgBracketRecordDto;
  lit: boolean;
  icons: { [title: string]: string };
  historyOpen: boolean;
  onHistory: () => void;
}) {
  let className = "lfg-record";
  if (lit) {
    className += " lit";
  }
  let title: string | undefined;
  //retail's titles come from rating alone; MoP Classic's depend on the ladder's cutoffs, so none there
  if (getFlavor() === "retail") {
    title = retailTier(record.rating)?.title;
  }
  let icon: string | undefined;
  if (title) {
    icon = icons[title];
  }
  const games = record.won + record.lost;
  let ratingText = "–";
  if (record.rating) {
    ratingText = record.rating.toLocaleString();
  }
  let bestText = "–";
  if (record.best) {
    bestText = record.best.toLocaleString();
  }
  return (
    <div className={className}>
      <div className="flex items-center justify-between gap-2">
        <span className="text-sm text-white/75">{record.bracket} Arena</span>
        {title && (
          <span className={`flex items-center gap-1.5 text-sm font-semibold ${TitleColors(title)}`} title="The title this season's rating earns">
            {icon && <img src={icon} alt="" className="lfg-tier-icon" />}
            {!icon && <span className="lfg-title-mark" aria-hidden />}
            {title}
          </span>
        )}
      </div>
      <div className="mt-2 whitespace-nowrap">
        <span className="text-[26px] leading-none font-bold tabular-nums">{ratingText}</span>
        <span className="ml-1 text-base font-bold">CR</span>
        <span className="ml-1.5 text-sm text-white/50 tabular-nums">/ {bestText} XP</span>
      </div>
      <div className="mt-2 flex items-center justify-between gap-2">
        <span className="text-xs text-white/50 tabular-nums">
          {games > 0 && <>Record: {record.won} – {record.lost} ({winRate(record.won, games)}% Winrate)</>}
          {games === 0 && "No games this season"}
        </span>
        {record.rating > 0 && (
          <button type="button" className={historyButtonClass(historyOpen)} onClick={onHistory} aria-pressed={historyOpen}
            aria-label={`${record.bracket} rating history`} title="Rating history">
            <TrendIcon />
          </button>
        )}
      </div>
    </div>
  );
}

function historyButtonClass(open: boolean): string {
  if (open) {
    return "lfg-trend-button on";
  }
  return "lfg-trend-button";
}

//a line going up, for the rating history button
function TrendIcon() {
  return (
    <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round"
      strokeLinejoin="round" aria-hidden>
      <polyline points="22 7 13.5 15.5 8.5 10.5 2 17" />
      <polyline points="16 7 22 7 22 13" />
    </svg>
  );
}

function winRate(won: number, games: number): string {
  return ((won / games) * 100).toFixed(1);
}
