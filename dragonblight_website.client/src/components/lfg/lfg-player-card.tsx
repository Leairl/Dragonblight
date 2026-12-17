import { CSSProperties, ReactNode, useEffect, useState } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { CalendarIcon, ChatBubbleIcon, CheckCircledIcon, Cross2Icon, ExternalLinkIcon, SpeakerLoudIcon } from "@radix-ui/react-icons";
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
  //the team brackets on one row, the posted spec's Shuffle and Blitz on the next
  const records = player?.records ?? [];
  const teamRecords = records.filter(isTeamBracket);
  const soloRecords = records.filter((r) => !isTeamBracket(r));
  let teamColumns = "sm:grid-cols-2";
  if (teamRecords.length >= 3) {
    teamColumns = "sm:grid-cols-3";
  }
  const historyRecord = records.find((r) => r.bracket === history);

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
        <div className={`grid gap-3 sm:grid-cols-2 ${teamColumns}`}>
          {!player && !error && [0, 1].map((i) => <div key={i} className="lfg-record lfg-record-loading" />)}
          {teamRecords.map((r) => (
            <Record key={r.bracket} record={r} icons={player?.tierIcons ?? {}}
              historyOpen={history === r.bracket} onHistory={() => toggleHistory(r.bracket)} />
          ))}
        </div>
        {soloRecords.length > 0 && (
          <div className="mt-3 grid gap-3 sm:grid-cols-2">
            {soloRecords.map((r) => (
              <Record key={r.bracket} record={r} spec={shown.spec} icons={player?.tierIcons ?? {}}
                historyOpen={history === r.bracket} onHistory={() => toggleHistory(r.bracket)} />
            ))}
          </div>
        )}
        {historyRecord && (
          <div className="lfg-history">
            <div className="flex items-center justify-between gap-2 mb-1">
              <span className="text-sm font-semibold">{bracketName(historyRecord)} rating history</span>
              <button type="button" className="lfg-icon-button" aria-label="Close rating history" onClick={() => setHistory(null)}>
                <Cross2Icon />
              </button>
            </div>
            <RatingHistoryChart key={historyRecord.bracket} region={c.region} server={c.realmSlug} characterName={c.name}
              bracketType={historyType(historyRecord)} specId={historyRecord.specId || undefined} />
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

      <Availability posting={shown} />
      <Equipment gear={player?.gear} />
    </div>
  );
}

//voice, schedule and the note, one row each with its icon; only the ones the poster filled in
function Availability({ posting }: { posting: Dragonblight.LfgPostingDto }) {
  const items: { label: string; value: string; icon: ReactNode }[] = [];
  if (posting.voice && voiceLabels[posting.voice]) {
    items.push({ label: "Voice", value: voiceLabels[posting.voice], icon: <SpeakerLoudIcon /> });
  }
  if (posting.schedule) {
    items.push({ label: "Schedule", value: posting.schedule, icon: <CalendarIcon /> });
  }
  if (posting.note) {
    items.push({ label: "Notes", value: posting.note, icon: <ChatBubbleIcon /> });
  }
  if (items.length === 0) {
    return null;
  }
  return (
    <section className="lfg-sheet-section">
      <h3 className="lfg-sheet-heading">Availability, voice & preferences</h3>
      <dl className="lfg-facts">
        {items.map((item) => (
          <div key={item.label} className="lfg-fact">
            <dt><span className="lfg-fact-icon" aria-hidden>{item.icon}</span>{item.label}</dt>
            <dd>{item.value}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

//the character's equipped item level and secondary stats from Blizzard, highest stat first; zeros left out
function Equipment({ gear }: { gear: Dragonblight.LfgGearDto | undefined }) {
  if (!gear || !gear.itemLevel) {
    return null;
  }
  const stats: [string, number][] = [
    ["Crit", gear.crit], ["Haste", gear.haste], ["Mastery", gear.mastery], ["Versatility", gear.versatility],
  ];
  const shown = stats.filter(([, v]) => v > 0).sort((a, b) => b[1] - a[1]);
  return (
    <section className="lfg-sheet-section">
      <h3 className="lfg-sheet-heading">Equipment & stats</h3>
      <div className="lfg-gear">
        <div className="lfg-stat lfg-stat-ilvl">
          <span>Item level</span>
          <b>{gear.itemLevel}</b>
        </div>
        {shown.map(([name, value]) => (
          <div key={name} className="lfg-stat">
            <span>{name}</span>
            <b>{value.toFixed(1)}%</b>
          </div>
        ))}
      </div>
    </section>
  );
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

//2v2, 3v3 and 5v5, as opposed to Shuffle and Blitz; a record from a server older than the type counts as one
function isTeamBracket(record: Dragonblight.LfgBracketRecordDto): boolean {
  if (!record.type) {
    return true;
  }
  return record.type.startsWith("ARENA");
}

//the bracket type rating history is kept under
function historyType(record: Dragonblight.LfgBracketRecordDto): string {
  if (record.type) {
    return record.type;
  }
  return `ARENA_${record.bracket}`;
}

//"2v2 Arena", "3v3 Arena", "Solo Shuffle", "Blitz"
function bracketName(record: Dragonblight.LfgBracketRecordDto): string {
  if (record.bracket === "Shuffle") {
    return "Solo Shuffle";
  }
  if (record.bracket === "Blitz") {
    return "Blitz";
  }
  return `${record.bracket} Arena`;
}

//one bracket's card: rating, XP (team brackets), the title the current rating earns (retail) with its rank icon,
//and this season's wins and losses with a win-rate bar
function Record({ record, spec, icons, historyOpen, onHistory }: {
  record: Dragonblight.LfgBracketRecordDto;
  spec?: string;
  icons: { [title: string]: string };
  historyOpen: boolean;
  onHistory: () => void;
}) {
  let title: string | undefined;
  //retail's titles come from rating alone; MoP Classic's depend on the ladder's cutoffs, so none there
  if (getFlavor() === "retail" && record.rating > 0) {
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
  let rate = 0;
  if (games > 0) {
    rate = (record.won / games) * 100;
  }
  return (
    <div className="lfg-record">
      <div className="flex items-start justify-between gap-2">
        <div className="min-w-0">
          <div className="lfg-record-name">{bracketName(record)}</div>
          {spec && <div className="text-xs text-white/45 truncate">{spec}</div>}
        </div>
        {title && (
          <span className={`lfg-record-title ${TitleColors(title)}`}>
            {icon && <img src={icon} alt="" className="lfg-tier-icon" />}
            {!icon && <span className="lfg-title-mark" aria-hidden />}
            {title}
          </span>
        )}
      </div>
      <div className="mt-3 flex items-baseline gap-1.5 whitespace-nowrap">
        <span className="text-[28px] leading-none font-bold tabular-nums">{ratingText}</span>
        <span className="text-xs font-semibold text-white/50">CR</span>
        {record.best > 0 && (
          <span className="ml-auto text-xs text-white/45 tabular-nums">XP <b className="text-white/75 font-semibold">{record.best.toLocaleString()}</b></span>
        )}
      </div>
      <div className="mt-3 flex items-center gap-3">
        <div className="min-w-0 flex-1">
          {games > 0 && (
            <>
              <div className="flex justify-between text-xs tabular-nums">
                <span className="text-white/60">{record.won}W – {record.lost}L</span>
                <span className="text-white/75 font-semibold">{rate.toFixed(1)}%</span>
              </div>
              <div className="lfg-winrate" aria-hidden><span style={{ width: `${rate}%` }} /></div>
            </>
          )}
          {games === 0 && <span className="text-xs text-white/40">No games this season</span>}
        </div>
        {record.rating > 0 && (
          <button type="button" className={historyButtonClass(historyOpen)} onClick={onHistory} aria-pressed={historyOpen}
            aria-label={`${bracketName(record)} rating history`} title="Rating history">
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
