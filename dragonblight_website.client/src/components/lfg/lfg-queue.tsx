import { ComponentPropsWithoutRef, ReactNode, useEffect, useState } from "react";
import { Link } from "react-router";
import { Select } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { getFlavor } from "../../helpers/game-flavor";
import { bracketLabel, errorMessage, lfgClient, slotLabel } from "./lfg-helpers";

//a link to a group's page; a group from the other game is a full page load, since the game is the path's first part
export function GroupLink({ flavor, groupId, children, ...rest }: { flavor: string; groupId: number; children: ReactNode }
  & Omit<ComponentPropsWithoutRef<"a">, "href">) {
  if (flavor === getFlavor()) {
    return <Link to={`/lfg/groups/${groupId}`} {...rest}>{children}</Link>;
  }
  return <a href={`/${flavor}/lfg/groups/${groupId}`} {...rest}>{children}</a>;
}

//what the player is queued for or grouped in, with the way out
export function QueuePanel({ me, catalog, onChange }: {
  me: Dragonblight.LfgMeDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const entries = me.queue ?? [];
  if (entries.length === 0) {
    return <div className="lfg-card lfg-muted">Not queued</div>;
  }
  return entries.map((e) => <Entry key={e.id} entry={e} me={me} ranges={catalog?.ratingRanges ?? []} onChange={onChange} />);
}

function entryTitle(entry: Dragonblight.LfgQueueEntryDto): string {
  const bracket = bracketLabel(entry.bracket);
  if (entry.status === Dragonblight.LfgQueueStatus.Queued) {
    return `Searching ${bracket}`;
  }
  if (entry.groupStatus === Dragonblight.LfgGroupStatus.Proposed) {
    if (entry.accepted) {
      return `${bracket} match accepted`;
    }
    return `${bracket} match found`;
  }
  return `In a ${bracket} group`;
}

function Entry({ entry, me, ranges, onChange }: {
  entry: Dragonblight.LfgQueueEntryDto;
  me: Dragonblight.LfgMeDto;
  ranges: number[];
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const posting = me.postings.find((p) => p.id === entry.postingId);
  const [className, spec] = entry.specKey.split(":");
  let what = slotLabel(entry.specKey);
  if (posting) {
    what = `${posting.character.name}, ${what}`;
  }
  let rating = "Unrated";
  if (entry.rating) {
    rating = String(entry.rating);
  }
  const queued = entry.status === Dragonblight.LfgQueueStatus.Queued;
  let otherGame = "";
  if (entry.flavor !== getFlavor()) {
    otherGame = " · Retail";
    if (entry.flavor === "classic") {
      otherGame = " · MoP Classic";
    }
  }
  let groupClass = "lfg-button";
  if (entry.groupStatus === Dragonblight.LfgGroupStatus.Proposed && !entry.accepted) {
    groupClass += " primary";
  }
  return (
    <div className="lfg-card lfg-queue-entry">
      <div className="lfg-who-queues">
        <img src={specIcon(className, spec)} alt="" onError={(e) => { e.currentTarget.src = classIcon(className); }} />
        <div className="min-w-0">
          <div className="lfg-heading">{entryTitle(entry)}</div>
          <div className="lfg-muted">{what} · {rating}{otherGame}</div>
        </div>
      </div>
      {queued && <Elapsed since={entry.queuedAt} />}
      {queued && ranges.length > 0 && <RangePicker entry={entry} ranges={ranges} onChange={onChange} />}
      {entry.groupId && <GroupLink flavor={entry.flavor} groupId={entry.groupId} className={groupClass}>Open group</GroupLink>}
      {queued && <LeaveButton entry={entry} onChange={onChange} />}
    </div>
  );
}

function twoDigits(n: number): string {
  return String(n).padStart(2, "0");
}

//how long the search has been running, counting up: "6:12", "1:06:12"
function Elapsed({ since }: { since: Date | string }) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);
  const seconds = Math.max(0, Math.floor((now - new Date(since).getTime()) / 1000));
  const minutes = Math.floor(seconds / 60);
  let text = `${minutes}:${twoDigits(seconds % 60)}`;
  if (minutes >= 60) {
    text = `${Math.floor(minutes / 60)}:${twoDigits(minutes % 60)}:${twoDigits(seconds % 60)}`;
  }
  return <span className="lfg-number" title="Time in queue">{text}</span>;
}

//how far apart the group's ratings may be; everyone in a group has to allow the spread, so a wider range only helps
//with players who also allow it
function RangePicker({ entry, ranges, onChange }: {
  entry: Dragonblight.LfgQueueEntryDto;
  ranges: number[];
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const [busy, setBusy] = useState(false);
  async function pick(value: string) {
    setBusy(true);
    try {
      onChange(await lfgClient.setQueueRange({ id: entry.id, ratingRange: Number(value) }));
    } catch (e) {
      alert(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }
  return (
    <label className="lfg-pick">
      <span>Range</span>
      <Select.Root value={String(entry.ratingRange)} disabled={busy} onValueChange={pick}>
        <Select.Trigger variant="ghost" aria-label="Rating range" />
        <Select.Content position="popper">
          {ranges.map((r) => <Select.Item key={r} value={String(r)}>±{r}</Select.Item>)}
        </Select.Content>
      </Select.Root>
    </label>
  );
}

function LeaveButton({ entry, onChange }: { entry: Dragonblight.LfgQueueEntryDto; onChange: (me: Dragonblight.LfgMeDto) => void }) {
  const [busy, setBusy] = useState(false);
  async function leave() {
    setBusy(true);
    try {
      onChange(await lfgClient.leaveQueue({ id: entry.id }));
    } catch (e) {
      alert(errorMessage(e));
      setBusy(false);
    }
  }
  return <button type="button" className="lfg-button" disabled={busy} onClick={leave}>Leave queue</button>;
}

//the Queue button on one of the player's postings; where the posting stands instead, once it's in
export function QueueButton({ posting, me, onChange }: {
  posting: Dragonblight.LfgPostingDto;
  me: Dragonblight.LfgMeDto;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const [busy, setBusy] = useState(false);
  const entry = me.queue.find((e) => e.postingId === posting.id);
  if (entry) {
    if (entry.status === Dragonblight.LfgQueueStatus.Queued) {
      return <span className="lfg-status on">In queue</span>;
    }
    return <span className="lfg-status on">Grouped</span>;
  }
  async function queue() {
    setBusy(true);
    try {
      onChange(await lfgClient.queue({ postingId: posting.id }));
    } catch (e) {
      alert(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }
  let label = "Queue";
  if (busy) {
    label = "Queueing…";
  }
  return <button type="button" className="lfg-button primary" disabled={busy} onClick={queue}>{label}</button>;
}
