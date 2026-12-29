import { CSSProperties, FormEvent, ReactNode, useState } from "react";
import { Button, Callout, Select } from "@radix-ui/themes";
import { ReloadIcon } from "@radix-ui/react-icons";
import { useNavigate } from "react-router";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { getFlavor } from "../../helpers/game-flavor";
import { classColor, errorMessage, fitsShape, lfgClient, postable, timeAgo, voiceLabels } from "./lfg-helpers";
import CompositionPicker from "./composition-picker";
import PostingTable, { Character, Ratings } from "./posting-table";
import { BracketTabs } from "./posting-parts";
import { QueueButton, QueuePanel } from "./lfg-queue";
import { plainRealmName } from "../../helpers/realmNameHelper";

//the signed-in player's own LFG in this flavor: their postings, then their characters beside the posting form
export default function MyLfg({ me, catalog, onChange }: {
  me: Dragonblight.LfgMeDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const postCharacters = postable(me.characters, catalog);
  return (
    <div className="flex flex-col gap-6 pt-3">
      <Section title={`Your postings (${me.postings.length})`}>
        {me.postings.length === 0 && <div className="lfg-card lfg-muted">Nothing posted yet</div>}
        {me.postings.length > 0 && (
          <PostingTable postings={me.postings} catalog={catalog} action={(p) => <ClosePosting id={p.id} onChange={onChange} />} />
        )}
      </Section>
      <div className="grid gap-6 lg:grid-cols-2 items-start">
        <Section title="Post a character">
          <div className="lfg-card">
            {postCharacters.length > 0 && <NewPosting characters={postCharacters} catalog={catalog} onChange={onChange} />}
            {postCharacters.length === 0 && <span className="lfg-muted">No level {catalog?.postingLevel ?? 90} characters</span>}
          </div>
        </Section>
        <Characters characters={me.characters} catalog={catalog} onChange={onChange} />
      </div>
    </div>
  );
}

//the Queue tab: the queue itself, and the postings that can join it
export function MyQueue({ me, catalog, onChange }: {
  me: Dragonblight.LfgMeDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  return (
    <div className="flex flex-col gap-4 pt-3">
      <QueuePanel me={me} catalog={catalog} onChange={onChange} />
      {me.postings.length === 0 && <div className="lfg-card lfg-muted">Nothing posted yet</div>}
      {me.postings.length > 0 && (
        <PostingTable postings={me.postings} catalog={catalog} action={(p) => <QueueButton posting={p} me={me} onChange={onChange} />} />
      )}
      {import.meta.env.DEV && <DevTestMatch hasPosting={me.postings.length > 0} />}
    </div>
  );
}

function Section({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <section className="min-w-0">
      <div className="flex items-center justify-between gap-3 min-h-9 mb-1">
        <h2 className="lfg-heading whitespace-nowrap">{title}</h2>
        {action}
      </div>
      {children}
    </section>
  );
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
      <span className="flex items-center gap-1 lfg-muted whitespace-nowrap">
        {updated}
        <button type="button" className="lfg-icon-button" disabled={refreshing} onClick={refresh}
          aria-label="Refresh ratings" title="Refresh ratings">
          <ReloadIcon className={iconClass} />
        </button>
      </span>
    );
  }

  //MoP Classic has 5v5; only its best rating is shown, since there's no 5v5 to post in
  const fives = getFlavor() === "classic";
  let tableClass = "lfg-characters";
  if (fives) {
    tableClass += " fives";
  }

  return (
    <Section title={`Your characters (${characters.length})`} action={action}>
      {error && <Callout.Root color="red" mb="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {characters.length === 0 && <div className="lfg-card lfg-muted">No characters found</div>}
      {characters.length > 0 && (
        <div className="lfg-table-box">
          <div className={tableClass} role="table">
            <div className="lfg-row lfg-row-head" role="row">
              <span role="columnheader">Character</span>
              <span className="lfg-cell-3v3" role="columnheader">3v3</span>
              <span className="lfg-cell-2v2" role="columnheader">2v2</span>
              {fives && <span className="lfg-cell-5v5" role="columnheader">5v5</span>}
            </div>
            {shown.map((c) => (
              <div key={c.id} className="lfg-row" role="row">
                <div role="cell">
                  <Character className={c.className} level={c.level} realm={c.realmName} region={c.region}
                    name={<span className="lfg-name" style={{ color: classColor(catalog, c.className) }}>{c.name}</span>} />
                </div>
                <div className="lfg-cell-3v3" role="cell"><Ratings current={c.rating3v3} best={c.best3v3} /></div>
                <div className="lfg-cell-2v2" role="cell"><Ratings current={c.rating2v2} best={c.best2v2} /></div>
                {fives && <div className="lfg-cell-5v5" role="cell"><Ratings current={0} best={c.best5v5} /></div>}
              </div>
            ))}
          </div>
        </div>
      )}
      {characters.length > FIRST_CHARACTERS && (
        <button type="button" className="lfg-text-link mt-3" onClick={() => setShowAll(!showAll)}>
          {showAll && "Show fewer"}
          {!showAll && `Show all ${characters.length}`}
        </button>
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
    <Button size="1" variant="soft" color="amber" className="self-start" disabled={busy || !hasPosting} onClick={run}
      title="Development only: a found group with a test Resto Druid and Frost Mage">
      Test match
    </Button>
  );
}

//the voice dropdown's "not set" (Radix selects can't hold an empty value)
const NO_VOICE = "unset";

//the form that puts a character on the board, on My LFG and over the board
export function NewPosting({ characters, catalog, onChange }: {
  characters: Dragonblight.LfgCharacterDto[];
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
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
  return (
    <form onSubmit={submit} className="lfg-form">
      <div className="lfg-fields">
        <label className="lfg-field">
          <span>Character</span>
          <Select.Root value={String(character?.id ?? "")} onValueChange={setCharacterId}>
            <Select.Trigger variant="ghost" />
            <Select.Content position="popper" className="lfg-form-list">
              {characters.map((c) => (
                <Select.Item key={c.id} value={String(c.id)}>
                  <span style={{ color: classColor(catalog, c.className) }} className="font-medium">{c.name}</span>
                  <span className="text-white/60"> · {plainRealmName(c.realmName)}</span>
                </Select.Item>
              ))}
            </Select.Content>
          </Select.Root>
        </label>
        <div className="lfg-field">
          <span id="lfg-spec-label">Spec</span>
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
        <div className="lfg-field">
          <span>Bracket</span>
          <BracketTabs value={bracket} onChange={(v) => setBracket(v as Dragonblight.LfgBracket)} options={[
            { value: Dragonblight.LfgBracket.TwoVsTwo, label: "2v2" },
            { value: Dragonblight.LfgBracket.ThreeVsThree, label: "3v3" },
          ]} />
        </div>
      </div>

      <div className="lfg-field">
        <span>Looking for</span>
        <CompositionPicker catalog={catalog} bracket={bracket} role={role} comps={comps} onChange={setPicked}
          you={{ className: character?.className ?? "", spec }} />
      </div>

      <div className="lfg-fields">
        <label className="lfg-field">
          <span>Voice</span>
          <Select.Root value={voice} onValueChange={setVoice}>
            <Select.Trigger variant="ghost" />
            <Select.Content position="popper" className="lfg-form-list">
              <Select.Item value={NO_VOICE}>Not set</Select.Item>
              {Object.entries(voiceLabels).map(([value, label]) => <Select.Item key={value} value={value}>{label}</Select.Item>)}
            </Select.Content>
          </Select.Root>
        </label>
        <label className="lfg-field flex-1">
          <span>Schedule</span>
          <input className="lfg-input" maxLength={80} value={schedule} onChange={(e) => setSchedule(e.target.value)}
            placeholder="Mon–Thu 7–11 PM EST" />
        </label>
      </div>

      <label className="lfg-field">
        <span>Note</span>
        <textarea className="lfg-input" maxLength={500} rows={2} value={note} onChange={(e) => setNote(e.target.value)} />
      </label>

      {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      <button type="submit" className="lfg-button primary self-start" disabled={saving || !spec || comps.length === 0}>{postLabel}</button>
    </form>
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
  return <button type="button" className="lfg-button" disabled={busy} onClick={close}>Close</button>;
}
