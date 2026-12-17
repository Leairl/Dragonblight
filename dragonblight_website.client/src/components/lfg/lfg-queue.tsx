import { ComponentPropsWithoutRef, ReactNode, useState } from "react";
import { Link } from "react-router";
import { Badge, Button, Flex, Select, Text, Tooltip } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { getFlavor } from "../../helpers/game-flavor";
import { bracketLabel, errorMessage, lfgClient, slotLabel, timeAgo } from "./lfg-helpers";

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
    return (
      <Text as="p" size="2" color="gray">Not queued.</Text>
    );
  }
  return (
    <Flex direction="column" gap="2">
      {entries.map((e) => <EntryRow key={e.id} entry={e} me={me} ranges={catalog?.ratingRanges ?? []} onChange={onChange} />)}
    </Flex>
  );
}

function EntryStatus({ entry }: { entry: Dragonblight.LfgQueueEntryDto }) {
  if (entry.status === Dragonblight.LfgQueueStatus.Queued) {
    return <Badge color="amber" variant="soft">Searching · {timeAgo(entry.queuedAt)}</Badge>;
  }
  if (entry.groupStatus === Dragonblight.LfgGroupStatus.Proposed) {
    if (entry.accepted) {
      return <Badge color="blue" variant="soft">Accepted · waiting on the others</Badge>;
    }
    return <Badge color="blue" variant="solid">Group found: accept it</Badge>;
  }
  return <Badge color="green" variant="soft">In a group</Badge>;
}

function EntryRow({ entry, me, ranges, onChange }: {
  entry: Dragonblight.LfgQueueEntryDto;
  me: Dragonblight.LfgMeDto;
  ranges: number[];
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const posting = me.postings.find((p) => p.id === entry.postingId);
  let what = slotLabel(entry.specKey);
  if (posting) {
    what = `${posting.spec} ${posting.character.className} · ${posting.character.name}`;
  }
  let rating = "unrated";
  if (entry.rating) {
    rating = String(entry.rating);
  }
  let otherGame: ReactNode = null;
  if (entry.flavor !== getFlavor()) {
    let name = "Retail";
    if (entry.flavor === "classic") {
      name = "MoP Classic";
    }
    otherGame = <Badge color="gray" variant="outline">{name}</Badge>;
  }
  return (
    <Flex justify="between" align="center" gap="3" wrap="wrap" className="lfg-queue-entry">
      <div className="min-w-0">
        <Flex gap="2" align="center" wrap="wrap">
          <span className="lfg-bracket">{bracketLabel(entry.bracket)}</span>
          <EntryStatus entry={entry} />
          {otherGame}
        </Flex>
        <Text as="div" size="1" color="gray" mt="1">{what} · matching at {rating} ±{entry.ratingRange}</Text>
      </div>
      <Flex gap="2" align="center">
        {entry.status === Dragonblight.LfgQueueStatus.Queued && ranges.length > 0 && (
          <RangePicker entry={entry} ranges={ranges} onChange={onChange} />
        )}
        {entry.groupId && (
          <Button asChild size="1">
            <GroupLink flavor={entry.flavor} groupId={entry.groupId}>Open group</GroupLink>
          </Button>
        )}
        {entry.status === Dragonblight.LfgQueueStatus.Queued && <LeaveButton entry={entry} onChange={onChange} />}
      </Flex>
    </Flex>
  );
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
    <Tooltip content="How far apart your group's ratings may be. Widen it to find players sooner.">
      <div>
        <Select.Root size="1" value={String(entry.ratingRange)} disabled={busy} onValueChange={pick}>
          <Select.Trigger variant="soft" color="gray" aria-label="Rating range" />
          <Select.Content>
            {ranges.map((r) => <Select.Item key={r} value={String(r)}>Rating ±{r}</Select.Item>)}
          </Select.Content>
        </Select.Root>
      </div>
    </Tooltip>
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
  return <Button size="1" variant="soft" color="gray" disabled={busy} onClick={leave}>Leave queue</Button>;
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
      return <Badge color="amber" variant="soft">In queue</Badge>;
    }
    return <Badge color="green" variant="soft">Grouped</Badge>;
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
  return <Button size="1" disabled={busy} onClick={queue}>{label}</Button>;
}
