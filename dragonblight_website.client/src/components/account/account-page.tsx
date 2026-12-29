import { FormEvent, ReactNode, useCallback, useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { Badge, Button, Callout, Dialog, Flex, Switch, Text, TextField } from "@radix-ui/themes";
import { Pencil1Icon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon } from "../../helpers/classIconHelper";
import { battleName, classColor, errorMessage, lfgClient, publishMe, regionLabel, signInHref, useLfgCatalog } from "../lfg/lfg-helpers";
import { DevSignIn } from "../lfg/lfg-page";
import ProfileIcon from "./profile-icon";
import { getFlavor } from "../../helpers/game-flavor";
import { ClassColor } from "../../helpers/classColorHelper";
import "../lfg/lfg.css";

//match emails stay hidden until the Resend domain is ready to send; true shows the section again
const showEmail = false;

const supporterClient = new Dragonblight.SupporterClient();

//the player's Dragonblight account: signing up and in are both Battle.net sign-in. Signed in, they choose whether
//to get LFG match emails and which of their characters show on the profiles' alt lists.
export default function AccountPage() {
  const catalog = useLfgCatalog();
  const [search, setSearch] = useSearchParams();
  const notice = search.get("notice");
  const problem = search.get("error");
  const [me, setMe] = useState<Dragonblight.LfgMeDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    lfgClient.me()
      .then((m) => {
        setMe(m);
        setError(null);
      })
      .catch((e) => setError(errorMessage(e)));
  }, []);
  useEffect(load, [load]);
  //the nav bar shows who's signed in
  useEffect(() => {
    if (me) {
      publishMe(me);
    }
  }, [me]);

  async function signOut() {
    setMe(await lfgClient.signOutOfLfg());
  }

  function dismiss() {
    setSearch({}, { replace: true });
  }

  //the supporter links send back a code rather than a sentence
  let problemText = problem;
  if (problem === "patreon") {
    problemText = "Couldn't connect Patreon";
  }

  //signed in, the page is named after the player's Battle.net name
  let title = "Account";
  if (me?.signedIn) {
    title = battleName(me.battleTag);
  }

  return (
    <div className="lfg-page account-page">
      <header className="account-header">
        {me?.signedIn && <ProfileIconPicker me={me} onChange={setMe} />}
        <div className="min-w-0 flex-1">
          <h1 className="lfg-title truncate">{title}</h1>
          {me?.signedIn && <Text as="div" size="2" color="gray" className="tabular-nums">{me.battleTag}</Text>}
        </div>
        {me?.signedIn && <Button variant="soft" color="gray" onClick={signOut}>Sign out</Button>}
      </header>

      {notice && (
        <Callout.Root color="green" mb="4">
          <Callout.Text>{notice} <button className="underline" onClick={dismiss}>Dismiss</button></Callout.Text>
        </Callout.Root>
      )}
      {problem && (
        <Callout.Root color="red" mb="4">
          <Callout.Text>{problemText} <button className="underline" onClick={dismiss}>Dismiss</button></Callout.Text>
        </Callout.Root>
      )}
      {error && <Callout.Root color="red" mb="4"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      {!me && !error && <Text color="gray">Loading…</Text>}
      {me && !me.signedIn && <SignedOut onSignedIn={setMe} />}
      {me?.signedIn && (
        <div className="flex flex-col gap-4">
          <SupporterSection key={me.battleTag} />
          {/* alt lists are on retail and MoP Classic profiles */}
          {getFlavor() !== "forever" && <AltVisibility me={me} catalog={catalog} onChange={setMe} />}
          {showEmail && <EmailSection me={me} onChange={setMe} />}
        </div>
      )}
    </div>
  );
}

function Section({ title, aside, children }: { title: string; aside?: ReactNode; children: ReactNode }) {
  return (
    <section className="lfg-section">
      <div className="flex items-center justify-between gap-3 mb-3">
        <h2 className="lfg-section-title">{title}</h2>
        {aside}
      </div>
      {children}
    </section>
  );
}

//the picker's sections, in this order; a game with no portraits is left out
const avatarGames = [
  { key: "retail", label: "Retail" },
  { key: "classic", label: "Mists of Pandaria" },
  { key: "forever", label: "Forever" },
];

//the header's profile icon: hovering shows a pencil, and clicking opens the portraits of the player's characters
function ProfileIconPicker({ me, onChange }: {
  me: Dragonblight.LfgMeDto;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const [open, setOpen] = useState(false);
  const [choices, setChoices] = useState<Dragonblight.LfgAvatarChoiceDto[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function show(next: boolean) {
    setOpen(next);
    if (!next || choices) {
      return;
    }
    setError(null);
    try {
      setChoices(await lfgClient.avatarChoices());
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  async function pick(characterId: number) {
    setError(null);
    setBusy(true);
    try {
      onChange(await lfgClient.setAvatar({ id: characterId }));
      setOpen(false);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Dialog.Root open={open} onOpenChange={show}>
      <Dialog.Trigger>
        <button type="button" className="account-avatar" aria-label="Change profile icon">
          <ProfileIcon url={me.avatarUrl} size={56} />
          <span className="account-avatar-edit"><Pencil1Icon width={20} height={20} aria-hidden /></span>
        </button>
      </Dialog.Trigger>
      <Dialog.Content maxWidth="720px" className="account-avatar-dialog">
        <Dialog.Title align="center" size="6" mb="5">Choose a profile icon</Dialog.Title>
        {!choices && !error && <Text as="div" align="center" color="gray">Loading…</Text>}
        {choices && choices.length === 0 && <Text as="div" align="center" color="gray">No portraits</Text>}
        {choices && avatarGames.map((game) => {
          const inGame = choices.filter((c) => c.game === game.key);
          if (inGame.length === 0) {
            return null;
          }
          return (
            <section key={game.key} className="account-avatar-game">
              <h3 className="lfg-section-title">{game.label}</h3>
              <div className="account-avatar-grid">
                {inGame.map((c) => {
                  let className = "account-avatar-choice";
                  if (c.avatarUrl === me.avatarUrl) {
                    className += " on";
                  }
                  return (
                    <button key={c.characterId} type="button" className={className} disabled={busy} onClick={() => pick(c.characterId)}
                      title={c.name} aria-label={`Use ${c.name}'s portrait`}>
                      <img src={c.avatarUrl} alt="" />
                      <span className="truncate" style={{ color: ClassColor.get(c.className) }}>{c.name}</span>
                    </button>
                  );
                })}
              </div>
            </section>
          );
        })}
        {error && <Callout.Root color="red" size="1" mt="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        <Flex justify="center" gap="3" mt="5">
          {me.avatarUrl && <Button variant="soft" color="gray" disabled={busy} onClick={() => pick(0)}>Remove</Button>}
          <Dialog.Close><Button variant="soft" color="gray">Done</Button></Dialog.Close>
        </Flex>
      </Dialog.Content>
    </Dialog.Root>
  );
}

function SignedOut({ onSignedIn }: { onSignedIn: (me: Dragonblight.LfgMeDto) => void }) {
  return (
    <section className="lfg-section max-w-xl">
      <Flex direction="column" gap="3" align="start">
        <Text size="4" weight="bold">Sign up or log in</Text>
        <Button size="3" asChild><a href={signInHref("account")}>Continue with Battle.net</a></Button>
        {import.meta.env.DEV && getFlavor() !== "forever" && <DevSignIn onSignedIn={onSignedIn} />}
      </Flex>
    </section>
  );
}

//the player's Patreon pledge, and the Twitch channel a supporter is featured with on the home page
function SupporterSection() {
  const [status, setStatus] = useState<Dragonblight.SupporterStatus | null>(null);
  const [login, setLogin] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [twitchError, setTwitchError] = useState<string | null>(null);

  function show(next: Dragonblight.SupporterStatus) {
    setStatus(next);
    setLogin(next?.twitchLogin ?? "");
  }

  useEffect(() => {
    let ignore = false;
    supporterClient.me()
      .then((next) => {
        if (!ignore) {
          show(next);
        }
      })
      //the rest of the account works without it
      .catch(() => undefined);
    return () => {
      ignore = true;
    };
  }, []);

  async function disconnect() {
    if (!confirm("Disconnect Patreon?")) {
      return;
    }
    setError(null);
    setBusy(true);
    try {
      show(await supporterClient.disconnectPatreon());
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  async function saveTwitch(next: string | null) {
    setTwitchError(null);
    setBusy(true);
    try {
      show(await supporterClient.setTwitch({ login: next ?? undefined }));
    } catch (e) {
      setTwitchError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  function submitTwitch(e: FormEvent) {
    e.preventDefault();
    saveTwitch(login.trim());
  }

  if (!status?.signedIn) {
    return null;
  }
  const saved = status.twitchLogin ?? "";
  //what is saved can always be removed, whatever the site or the pledge is up to now
  if (!status.patreonAvailable && !status.patreonLinked && !status.isSupporter && !saved) {
    return null;
  }

  const unchanged = login.trim().toLowerCase() === saved.toLowerCase();
  let twitchErrorId: string | undefined;
  if (twitchError) {
    twitchErrorId = "twitch-error";
  }

  return (
    <Section title="Supporter" aside={status.isSupporter && <img src="/Badges/supporter.png" alt="Supporter of Dragonblight" width={34} height={34} />}>
      <Flex direction="column" gap="4">
        {(status.patreonAvailable || status.patreonLinked) && (
          <Flex align="center" justify="between" gap="3" wrap="wrap">
            <Text size="2" weight="bold">Patreon</Text>
            {!status.patreonLinked && <Button variant="soft" asChild><a href="/api/Supporter/ConnectPatreon">Connect</a></Button>}
            {status.patreonLinked && (
              <Flex align="center" gap="3">
                {!status.patreonReconnect && <Badge color="green" variant="soft">Linked</Badge>}
                {status.patreonReconnect && status.patreonAvailable && <Button variant="soft" asChild><a href="/api/Supporter/ConnectPatreon">Reconnect</a></Button>}
                <Button variant="soft" color="gray" disabled={busy} onClick={disconnect}>Disconnect</Button>
              </Flex>
            )}
          </Flex>
        )}
        {error && <Callout.Root color="red" size="1"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        {status.isSupporter && (
          <form onSubmit={submitTwitch}>
            <Text as="label" htmlFor="twitch-login" size="2" weight="bold" className="mb-2 block">Twitch</Text>
            <Flex gap="2" wrap="wrap">
              <TextField.Root id="twitch-login" className="flex-1 min-w-48" placeholder="Twitch name" maxLength={100}
                autoComplete="off" autoCapitalize="none" spellCheck={false} value={login}
                aria-invalid={twitchError !== null} aria-describedby={twitchErrorId}
                onChange={(e) => {
                  setLogin(e.target.value);
                  setTwitchError(null);
                }} />
              <Button type="submit" variant="soft" disabled={busy || unchanged || !login.trim()}>Save</Button>
              {saved && <Button type="button" variant="soft" color="gray" disabled={busy} onClick={() => saveTwitch(null)}>Remove</Button>}
            </Flex>
            {twitchError && <Text as="div" id="twitch-error" role="alert" size="2" color="red" mt="2">{twitchError}</Text>}
          </form>
        )}
        {!status.isSupporter && saved && (
          <div>
            <Flex align="center" justify="between" gap="3" wrap="wrap">
              <Text size="2" weight="bold">Twitch</Text>
              <Flex align="center" gap="3">
                <Text size="2">{saved}</Text>
                <Button variant="soft" color="gray" disabled={busy} onClick={() => saveTwitch(null)}>Remove</Button>
              </Flex>
            </Flex>
            {twitchError && <Text as="div" role="alert" size="2" color="red" mt="2">{twitchError}</Text>}
          </div>
        )}
      </Flex>
    </Section>
  );
}

//where match emails go: Battle.net doesn't share the player's address, so they add one and confirm it
function EmailSection({ me, onChange }: { me: Dragonblight.LfgMeDto; onChange: (me: Dragonblight.LfgMeDto) => void }) {
  const [address, setAddress] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function save(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      onChange(await lfgClient.setEmail({ email: address }));
      setAddress("");
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  async function remove() {
    if (!confirm("Stop emails about your LFG matches?")) {
      return;
    }
    setBusy(true);
    try {
      onChange(await lfgClient.removeEmail());
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  let placeholder = "you@example.com";
  let buttonLabel = "Turn on match emails";
  if (me.email) {
    placeholder = "A different address";
    buttonLabel = "Change address";
  }

  return (
    <Section title="Email notifications">
      <Flex direction="column" gap="3">
        {!me.emailAvailable && (
          <Callout.Root color="amber" size="1"><Callout.Text>Emails aren't set up on this site yet, so none will be sent.</Callout.Text></Callout.Root>
        )}
        {me.email && (
          <Flex align="center" gap="2" wrap="wrap">
            <Badge color="green" variant="soft">On</Badge>
            <Text size="2">{me.email}</Text>
            <Button size="1" variant="ghost" color="gray" disabled={busy} onClick={remove}>Turn off</Button>
          </Flex>
        )}
        {me.pendingEmail && (
          <Text size="2" color="gray">Check {me.pendingEmail} for a confirmation link. It works for 24 hours.</Text>
        )}
        <form onSubmit={save}>
          <Flex gap="2" wrap="wrap">
            <TextField.Root type="email" required maxLength={254} className="flex-1 min-w-48" placeholder={placeholder}
              value={address} onChange={(e) => setAddress(e.target.value)} aria-label="Email address" />
            <Button type="submit" variant="soft" disabled={busy || !address}>{buttonLabel}</Button>
          </Flex>
        </form>
        {error && <Callout.Root color="red" size="1"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      </Flex>
    </Section>
  );
}

//a switch per character: shown on the alt lists of profiles, or hidden
function AltVisibility({ me, catalog, onChange }: {
  me: Dragonblight.LfgMeDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const [busy, setBusy] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function toggle(c: Dragonblight.LfgCharacterDto, shown: boolean) {
    setError(null);
    setBusy(c.id);
    try {
      onChange(await lfgClient.setAltVisibility({ id: c.id, hidden: !shown }));
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(null);
    }
  }

  const hiddenCount = me.characters.filter((c) => c.hiddenFromAlts).length;
  //highest level first; the same level goes by name in plain character-code order
  const characters = [...me.characters].sort(byLevelThenName);

  return (
    <Section title="Alt tracking" aside={hiddenCount > 0 && <Badge color="gray" variant="soft">{hiddenCount} hidden</Badge>}>
      <Flex direction="column" gap="3">
        {error && <Callout.Root color="red" size="1"><Callout.Text>{error}</Callout.Text></Callout.Root>}
        {characters.length === 0 && (
          <Text size="2" color="gray">No characters found.</Text>
        )}
        {characters.length > 0 && (
          <div className="lfg-list">
            {characters.map((c) => (
              <label key={c.id} className={altRowClass(c)}>
                <img src={classIcon(c.className)} alt="" className="account-alt-icon"
                  style={{ borderColor: classColor(catalog, c.className) }} />
                <div className="min-w-0 flex-1">
                  <Link to={`/profile/${c.region}/${c.realmSlug}/${c.name}`} className="font-semibold hover:underline" style={{ color: classColor(catalog, c.className) }}>
                    {c.name}
                  </Link>
                  <div className="text-xs text-white/50">{c.className} · {c.realmName} ({regionLabel(c.region)})</div>
                </div>
                <div className="account-alt-level">
                  <span>Level</span>
                  <b>{c.level}</b>
                </div>
                <Text size="1" color="gray" className="w-12 text-right">{shownLabel(c)}</Text>
                <Switch checked={!c.hiddenFromAlts} disabled={busy === c.id} onCheckedChange={(v) => toggle(c, v)}
                  aria-label={`Show ${c.name} on alt lists`} />
              </label>
            ))}
          </div>
        )}
      </Flex>
    </Section>
  );
}

function byLevelThenName(a: Dragonblight.LfgCharacterDto, b: Dragonblight.LfgCharacterDto): number {
  if (a.level !== b.level) {
    return b.level - a.level;
  }
  if (a.name < b.name) {
    return -1;
  }
  if (a.name > b.name) {
    return 1;
  }
  return 0;
}

function altRowClass(c: Dragonblight.LfgCharacterDto): string {
  if (c.hiddenFromAlts) {
    return "account-alt hidden-alt";
  }
  return "account-alt";
}

function shownLabel(c: Dragonblight.LfgCharacterDto): string {
  if (c.hiddenFromAlts) {
    return "Hidden";
  }
  return "Shown";
}
