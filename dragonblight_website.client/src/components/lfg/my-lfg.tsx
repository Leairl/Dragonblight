import { CSSProperties, FormEvent, ReactNode, useState } from "react";
import { Button, Callout, Flex, IconButton, SegmentedControl, Select, Table, Text, TextArea, TextField, Tooltip } from "@radix-ui/themes";
import { ReloadIcon } from "@radix-ui/react-icons";
import { useNavigate } from "react-router";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { getFlavor } from "../../helpers/game-flavor";
import { classColor, errorMessage, fitsShape, lfgClient, postable, regionLabel, timeAgo, voiceLabels } from "./lfg-helpers";
import CompositionPicker from "./composition-picker";
import LfgPostingCard from "./lfg-posting-card";
import { QueueButton, QueuePanel } from "./lfg-queue";

//the signed-in player's own LFG in this flavor: their characters in one column; posting one, and their postings,
//in the other
export default function MyLfg({ me, catalog, onChange }: {
  me: Dragonblight.LfgMeDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const postCharacters = postable(me.characters, catalog);
  return (
    <div className="grid gap-4 lg:grid-cols-2 items-start">
      <Characters characters={me.characters} catalog={catalog} onChange={onChange} />
      <Flex direction="column" gap="4">
        {postCharacters.length > 0 && <NewPosting characters={postCharacters} catalog={catalog} onChange={onChange} />}
        {me.characters.length > 0 && postCharacters.length === 0 && (
          <Section title="Post a character">
            <Text size="2" color="gray">Only level {catalog?.postingLevel ?? 90} characters can post.</Text>
          </Section>
        )}
        <Section title={`Your postings (${me.postings.length})`}>
          {me.postings.length === 0 && (
            <Text size="2" color="gray">Nothing posted yet.</Text>
          )}
          {me.postings.length > 0 && (
            <>
              <div className="@container"><div className="grid gap-3 @2xl:grid-cols-2">
                {me.postings.map((p) => (
                  <LfgPostingCard key={p.id} posting={p} catalog={catalog} actions={<ClosePosting id={p.id} onChange={onChange} />} />
                ))}
              </div></div>
            </>
          )}
        </Section>
      </Flex>
    </div>
  );
}

//the Queue tab: the queue itself, and the postings that can join it
export function MyQueue({ me, catalog, onChange }: {
  me: Dragonblight.LfgMeDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  //two columns of about 560px each, however wide the screen
  return (
    <div className="grid gap-4 lg:grid-cols-2 items-start max-w-[1132px]">
      <Section title="Queue" action={import.meta.env.DEV && <DevTestMatch hasPosting={me.postings.length > 0} />}>
        <QueuePanel me={me} catalog={catalog} onChange={onChange} />
      </Section>
      <Section title="Queue a posting">
        {me.postings.length === 0 && (
          <Text size="2" color="gray">No postings yet.</Text>
        )}
        {me.postings.length > 0 && (
          <div className="@container"><div className="grid gap-3 @2xl:grid-cols-2">
            {me.postings.map((p) => (
              <LfgPostingCard key={p.id} posting={p} catalog={catalog} actions={<QueueButton posting={p} me={me} onChange={onChange} />} />
            ))}
          </div></div>
        )}
      </Section>
    </div>
  );
}

function Section({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <section className="lfg-section">
      <Flex justify="between" align="center" mb="3" gap="3">
        <h2 className="lfg-section-title">{title}</h2>
        {action}
      </Flex>
      {children}
    </section>
  );
}

//a rating, or a dash when there isn't one
function Rating({ value }: { value: number }) {
  if (!value) {
    return <Text color="gray">–</Text>;
  }
  return <>{value}</>;
}

//"CR / XP", with a dash for a rating that isn't there
function RatingPair({ current, best }: { current: number; best: number }) {
  let currentText: ReactNode = <Text color="gray">–</Text>;
  if (current) {
    currentText = current;
  }
  let bestText: ReactNode = <Text color="gray">–</Text>;
  if (best) {
    bestText = best;
  }
  return <>{currentText} <Text color="gray">/</Text> {bestText}</>;
}

//characters shown before "Show all"
const FIRST_CHARACTERS = 8;

//the characters on the player's Battle.net account, with the ratings Blizzard reports. XP is the best of the class
//on the account, so every character of a class shows the same XP.
function Characters({ characters, catalog, onChange }: {
  characters: Dragonblight.LfgCharacterDto[];
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [showAll, setShowAll] = useState(false);

  async function refresh() {
    setError(null);
    setRefreshing(true);
    try {
      onChange(await lfgClient.refreshRatings());
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setRefreshing(false);
    }
  }

  //the most recent time Blizzard answered for any of them
  let updated = "";
  const times = characters.map((c) => new Date(c.ratingsUpdatedAt).getTime()).filter((t) => t > 0);
  if (times.length > 0) {
    updated = timeAgo(new Date(Math.max(...times)));
  }
  let shown = characters;
  if (!showAll) {
    shown = characters.slice(0, FIRST_CHARACTERS);
  }

  let action: ReactNode = undefined;
  if (characters.length > 0) {
    let iconClass = "";
    if (refreshing) {
      iconClass = "animate-spin";
    }
    action = (
      <Tooltip content="Refresh ratings from Blizzard">
        <IconButton size="2" variant="ghost" color="gray" disabled={refreshing} onClick={refresh} aria-label="Refresh ratings">
          <ReloadIcon className={iconClass} />
        </IconButton>
      </Tooltip>
    );
  }

  //MoP Classic has 5v5; only its XP is shown, since there's no 5v5 to post in
  const fives = getFlavor() === "classic";

  return (
    <Section title={`Your characters (${characters.length})`} action={action}>
      {error && <Callout.Root color="red" mb="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {characters.length === 0 && (
        <Text size="2" color="gray">No characters found.</Text>
      )}
      {characters.length > 0 && (
        <>
          {updated && <Text as="p" size="1" color="gray" mb="3">Updated {updated}</Text>}
          <Table.Root size="1">
            <Table.Header>
              <Table.Row>
                <Table.ColumnHeaderCell>Character</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell justify="end">2v2 CR / XP</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell justify="end">3v3 CR / XP</Table.ColumnHeaderCell>
                {fives && <Table.ColumnHeaderCell justify="end">5v5 XP</Table.ColumnHeaderCell>}
              </Table.Row>
            </Table.Header>
            <Table.Body>
              {shown.map((c) => (
                <Table.Row key={c.id} align="center">
                  <Table.Cell>
                    <Text weight="bold" style={{ color: classColor(catalog, c.className) }}>{c.name}</Text>
                    <Text as="div" size="1" color="gray">{c.level} {c.className} · {c.realmName} ({regionLabel(c.region)})</Text>
                  </Table.Cell>
                  <Table.Cell justify="end" className="tabular-nums whitespace-nowrap"><RatingPair current={c.rating2v2} best={c.best2v2} /></Table.Cell>
                  <Table.Cell justify="end" className="tabular-nums whitespace-nowrap"><RatingPair current={c.rating3v3} best={c.best3v3} /></Table.Cell>
                  {fives && <Table.Cell justify="end" className="tabular-nums whitespace-nowrap"><Rating value={c.best5v5} /></Table.Cell>}
                </Table.Row>
              ))}
            </Table.Body>
          </Table.Root>
          {characters.length > FIRST_CHARACTERS && (
            <Button size="1" variant="ghost" mt="3" onClick={() => setShowAll(!showAll)}>
              {showAll && "Show fewer"}
              {!showAll && `Show all ${characters.length}`}
            </Button>
          )}
        </>
      )}
    </Section>
  );
}

//only on the local dev server: puts the player in a found group with a test Resto Druid and Frost Mage around 2500
function DevTestMatch({ hasPosting }: { hasPosting: boolean }) {
  const navigate = useNavigate();
  const [busy, setBusy] = useState(false);
  async function run() {
    setBusy(true);
    try {
      const group = await lfgClient.devTestMatch();
      navigate(`/lfg/groups/${group.id}`);
    } catch (e) {
      alert(errorMessage(e));
      setBusy(false);
    }
  }
  return (
    <Button size="1" variant="soft" color="amber" disabled={busy || !hasPosting} onClick={run}
      title="Development only: a found group with a test Resto Druid and Frost Mage">
      Test match
    </Button>
  );
}

//the voice dropdown's "not set" (Radix selects can't hold an empty value)
const NO_VOICE = "unset";

//compact: the narrow version beside the board, with every field on its own row
export function NewPosting({ characters, catalog, onChange, compact }: {
  characters: Dragonblight.LfgCharacterDto[];
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
  compact?: boolean;
}) {
  const [characterChoice, setCharacterId] = useState("");
  const [bracket, setBracket] = useState<Dragonblight.LfgBracket>(Dragonblight.LfgBracket.ThreeVsThree);
  //the character picked, or the first one while none is (or the picked one was removed)
  const character = characters.find((c) => String(c.id) === characterChoice) ?? characters[0];
  const specs = catalog?.classes.find((c) => c.name === character?.className)?.specs ?? [];
  const [specChoice, setSpec] = useState("");
  //the spec follows the character: the one picked when it's the class's, else the class's first that isn't a tank
  let spec = specChoice;
  if (!specs.some((s) => s.name === specChoice)) {
    const firstPlayable = specs.find((s) => s.role !== Dragonblight.LfgRole.Tank) ?? specs[0];
    spec = firstPlayable?.name ?? "";
  }
  const role = specs.find((s) => s.name === spec)?.role;
  //the compositions added so far; ones that don't fit the chosen spec and bracket are left out
  const [picked, setPicked] = useState<string[][]>([]);
  const comps = picked.filter((c) => fitsShape(catalog, c, bracket, role));
  const [note, setNote] = useState("");
  const [voice, setVoice] = useState(NO_VOICE);
  const [schedule, setSchedule] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!character) {
      return;
    }
    setError(null);
    setSaving(true);
    try {
      let voiceValue: string | undefined;
      if (voice !== NO_VOICE) {
        voiceValue = voice;
      }
      onChange(await lfgClient.createPosting({
        characterId: character.id, bracket, spec, comps, note: note || undefined, voice: voiceValue, schedule: schedule || undefined,
      }));
      setNote("");
      setVoice(NO_VOICE);
      setSchedule("");
      setPicked([]);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  let postLabel = "Post";
  if (saving) {
    postLabel = "Posting…";
  }
  let fieldsClass = "flex flex-wrap gap-x-5 gap-y-3";
  let postClass = "self-start";
  if (compact) {
    fieldsClass = "flex flex-col gap-3";
    postClass = "w-full";
  }

  return (
    <Section title="Post a character">
      <form onSubmit={submit}>
        <Flex direction="column" gap="3">
          <div className={fieldsClass}>
            <label className="flex flex-col gap-1 min-w-0">
              <Text size="2" weight="medium">Character</Text>
              <Select.Root value={String(character?.id ?? "")} onValueChange={setCharacterId}>
                <Select.Trigger className="min-w-56" />
                <Select.Content position="popper">
                  {characters.map((c) => (
                    <Select.Item key={c.id} value={String(c.id)}>
                      <span style={{ color: classColor(catalog, c.className) }} className="font-medium">{c.name}</span>
                      <span className="text-white/50"> - {c.realmName}</span>
                    </Select.Item>
                  ))}
                </Select.Content>
              </Select.Root>
            </label>
            <div className="flex flex-col gap-1">
              <Text size="2" weight="medium" id="lfg-spec-label">Spec</Text>
              <div className="flex gap-1.5" role="radiogroup" aria-labelledby="lfg-spec-label"
                style={{ "--slot-color": classColor(catalog, character?.className) } as CSSProperties}>
                {specs.map((s) => {
                  const on = s.name === spec;
                  let className = "lfg-spec-pick";
                  if (on) {
                    className += " on";
                  }
                  return (
                    <button key={s.name} type="button" role="radio" aria-checked={on} className={className}
                      title={s.name} aria-label={s.name} onClick={() => setSpec(s.name)}>
                      <img src={specIcon(character?.className, s.name)} alt="" loading="lazy"
                        onError={(e) => { e.currentTarget.src = classIcon(character?.className); }} />
                    </button>
                  );
                })}
              </div>
            </div>
            <div className="flex flex-col gap-1">
              <Text size="2" weight="medium">Bracket</Text>
              <SegmentedControl.Root value={bracket} onValueChange={(v) => setBracket(v as Dragonblight.LfgBracket)}>
                <SegmentedControl.Item value={Dragonblight.LfgBracket.TwoVsTwo}>2v2</SegmentedControl.Item>
                <SegmentedControl.Item value={Dragonblight.LfgBracket.ThreeVsThree}>3v3</SegmentedControl.Item>
              </SegmentedControl.Root>
            </div>
          </div>

          <div className="flex flex-col gap-2">
            <Text size="2" weight="medium">Compositions you'd play</Text>
            <CompositionPicker catalog={catalog} bracket={bracket} role={role} comps={comps} onChange={setPicked}
              you={{ className: character?.className ?? "", spec }} />
          </div>

          <div className={fieldsClass}>
            <label className="flex flex-col gap-1 min-w-0">
              <Text size="2" weight="medium">Voice</Text>
              <Select.Root value={voice} onValueChange={setVoice}>
                <Select.Trigger className="min-w-48" />
                <Select.Content position="popper">
                  <Select.Item value={NO_VOICE}>Not set</Select.Item>
                  {Object.entries(voiceLabels).map(([value, label]) => <Select.Item key={value} value={value}>{label}</Select.Item>)}
                </Select.Content>
              </Select.Root>
            </label>
            <label className="flex flex-col gap-1 min-w-0 flex-1">
              <Text size="2" weight="medium">Schedule</Text>
              <TextField.Root maxLength={80} value={schedule} onChange={(e) => setSchedule(e.target.value)}
                placeholder="Mon–Thu 7–11 PM EST" />
            </label>
          </div>

          <label className="flex flex-col gap-1">
            <Text size="2" weight="medium">Note <Text color="gray" weight="regular">(optional)</Text></Text>
            <TextArea maxLength={500} rows={3} value={note} onChange={(e) => setNote(e.target.value)} />
          </label>

          {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
          <Button type="submit" size="3" className={postClass} disabled={saving || !spec || comps.length === 0}>{postLabel}</Button>
        </Flex>
      </form>
    </Section>
  );
}

function ClosePosting({ id, onChange }: { id: number; onChange: (me: Dragonblight.LfgMeDto) => void }) {
  const [busy, setBusy] = useState(false);
  async function close() {
    if (!confirm("Close this posting? It leaves the board.")) {
      return;
    }
    setBusy(true);
    try {
      onChange(await lfgClient.closePosting({ id }));
    } catch (e) {
      alert(errorMessage(e));
      setBusy(false);
    }
  }
  return <Button size="1" variant="soft" color="gray" disabled={busy} onClick={close}>Close</Button>;
}
