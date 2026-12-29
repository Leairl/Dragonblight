import { FormEvent, ReactNode, RefObject, useCallback, useEffect, useId, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { Badge, Button, Callout, Dialog, Flex, Switch, Text, TextField } from "@radix-ui/themes";
import { Pencil1Icon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon } from "../../helpers/classIconHelper";
import { battleName, errorMessage, lfgClient, linkProblem, publishMe, regionLabel, signInHref } from "../lfg/lfg-helpers";
import { DevSignIn } from "../lfg/lfg-page";
import BattleNetMark from "../lfg/battle-net-mark";
import ProfileIcon from "./profile-icon";
import { PatreonMark, TwitchMark } from "./brand-marks";
import { getFlavor } from "../../helpers/game-flavor";
import { ClassColor } from "../../helpers/classColorHelper";
import { forgetAlts } from "../profile/profile-alts/use-alts";
import { plainRealmName } from "../../helpers/realmNameHelper";
import "./account.css";

//match emails stay hidden until the Resend domain is ready to send; true shows the section again
const showEmail = false;

//the link in the confirmation email ends in #confirm-email=<token> (LfgEmailService.ConfirmPage)
const confirmHash = "#confirm-email=";

function confirmToken(): string | null {
  if (!window.location.hash.startsWith(confirmHash)) {
    return null;
  }
  return window.location.hash.slice(confirmHash.length);
}

function dropToken() {
  if (confirmToken() !== null) {
    window.history.replaceState(window.history.state, "", window.location.pathname + window.location.search);
  }
}

const supporterClient = new Dragonblight.SupporterClient();

//the player's Dragonblight account: signing up and in are both Battle.net sign-in. Signed in, they choose whether
//to get LFG match emails and which of their characters show on the profiles' alt lists.
export default function AccountPage() {
  const [search, setSearch] = useSearchParams();
  const problem = linkProblem(search);
  const [token, setToken] = useState(confirmToken);
  const [emailConfirmed, setEmailConfirmed] = useState(false);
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
  //the token doesn't stay in the address or the browser's history. A link opened while this page is already open only
  //changes the address
  useEffect(() => {
    function openLink() {
      const next = confirmToken();
      if (next !== null) {
        setToken(next);
        setEmailConfirmed(false);
        dropToken();
      }
    }
    dropToken();
    window.addEventListener("hashchange", openLink);
    return () => window.removeEventListener("hashchange", openLink);
  }, []);

  async function signOut() {
    setMe(await lfgClient.signOutOfLfg());
  }

  async function signOutEverywhere() {
    try {
      setMe(await lfgClient.signOutEverywhere());
    } catch (e) {
      setError(errorMessage(e));
    }
  }

  function confirmed(next: Dragonblight.LfgMeDto) {
    setMe(next);
    setToken(null);
    setEmailConfirmed(true);
  }

  function dismiss() {
    setSearch({}, { replace: true });
  }

  return (
    <div className="account-page">
      {token !== null && <ConfirmEmail key={token} token={token} onConfirmed={confirmed} />}
      {emailConfirmed && (
        <Callout.Root color="green" mb="4">
          <Callout.Text>Email confirmed. <button className="underline" onClick={() => setEmailConfirmed(false)}>Dismiss</button></Callout.Text>
        </Callout.Root>
      )}
      {problem && (
        <Callout.Root color="red" mb="4">
          <Callout.Text>{problem} <button className="underline" onClick={dismiss}>Dismiss</button></Callout.Text>
        </Callout.Root>
      )}
      {error && <Callout.Root color="red" mb="4"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      {!me && !error && <Text color="gray">Loading…</Text>}
      {me && !me.signedIn && <SignedOut onSignedIn={setMe} />}
      {me?.signedIn && <SignedIn key={me.battleTag} me={me} onChange={setMe} onSignOut={signOut} onSignOutEverywhere={signOutEverywhere} />}
    </div>
  );
}

//opening the emailed link confirms nothing by itself, since mail scanners open links too; the button does
function ConfirmEmail({ token, onConfirmed }: { token: string; onConfirmed: (me: Dragonblight.LfgMeDto) => void }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function confirmEmail() {
    setError(null);
    setBusy(true);
    try {
      onConfirmed(await lfgClient.confirmEmail({ token }));
    } catch (e) {
      setError(errorMessage(e));
      setBusy(false);
    }
  }

  return (
    <div className="account-card account-card-body account-confirm">
      <button type="button" className="account-button primary" disabled={busy} onClick={confirmEmail}>Confirm email</button>
      {error && <div role="alert" className="account-error">{error}</div>}
    </div>
  );
}

type SectionRef = RefObject<HTMLElement | null>;

//the page's sections, with a menu of them under the player's name
function SignedIn({ me, onChange, onSignOut, onSignOutEverywhere }: {
  me: Dragonblight.LfgMeDto;
  onChange: (me: Dragonblight.LfgMeDto) => void;
  onSignOut: () => void;
  onSignOutEverywhere: () => void;
}) {
  const [supporter, setSupporter] = useState<Dragonblight.SupporterStatus | null>(null);
  const supporterRef = useRef<HTMLElement>(null);
  const altsRef = useRef<HTMLElement>(null);
  const emailRef = useRef<HTMLElement>(null);

  useEffect(() => {
    let ignore = false;
    supporterClient.me()
      .then((next) => {
        if (!ignore) {
          setSupporter(next);
        }
      })
      //the rest of the account works without it
      .catch(() => undefined);
    return () => {
      ignore = true;
    };
  }, []);

  const showSupporter = hasSupporterSection(supporter);
  //someone with an email can always turn it off, as the match emails say
  const hasEmail = showEmail || Boolean(me.email) || Boolean(me.pendingEmail);

  return (
    <div className="account-layout">
      <aside className="account-side">
        <div className="account-who">
          <ProfileIconPicker me={me} onChange={onChange} />
          <div className="min-w-0">
            <h1 className="account-title">{battleName(me.battleTag)}</h1>
            <div className="account-tag">{me.battleTag}</div>
          </div>
        </div>
        <nav className="account-menu" aria-label="Account">
          {showSupporter && <button type="button" onClick={() => goToSection(supporterRef)}>Supporter</button>}
          <button type="button" onClick={() => goToSection(altsRef)}>Alt tracking</button>
          {hasEmail && <button type="button" onClick={() => goToSection(emailRef)}>Email</button>}
          <div className="account-sign-out">
            <button type="button" onClick={onSignOut}>Sign out</button>
            <button type="button" onClick={onSignOutEverywhere}>Sign out everywhere</button>
          </div>
        </nav>
      </aside>
      <div className="min-w-0">
        {supporter && showSupporter && <SupporterSection ref={supporterRef} status={supporter} onChange={setSupporter} />}
        <AltVisibility ref={altsRef} me={me} onChange={onChange} />
        {hasEmail && <EmailSection ref={emailRef} me={me} onChange={onChange} />}
      </div>
    </div>
  );
}

//the keyboard carries on from the section too
function goToSection(ref: SectionRef) {
  let behavior: ScrollBehavior = "smooth";
  if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
    behavior = "auto";
  }
  ref.current?.focus({ preventScroll: true });
  ref.current?.scrollIntoView({ behavior });
}

function Section({ ref, title, aside, children }: { ref: SectionRef; title: string; aside?: ReactNode; children: ReactNode }) {
  const titleId = useId();
  return (
    <section ref={ref} className="account-section" tabIndex={-1} aria-labelledby={titleId}>
      <div className="account-section-head">
        <h2 id={titleId} className="account-section-title">{title}</h2>
        {aside}
      </div>
      <div className="account-card">{children}</div>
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
          <ProfileIcon url={me.avatarUrl} size={84} />
          <span className="account-avatar-edit"><Pencil1Icon width={20} height={20} aria-hidden /></span>
        </button>
      </Dialog.Trigger>
      <Dialog.Content maxWidth="720px">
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
              <h3>{game.label}</h3>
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
    <section className="max-w-xl">
      <h1 className="account-title mb-3.5">Account</h1>
      <div className="account-card account-card-body">
        <Flex direction="column" gap="4" align="start">
          <h2 className="account-section-title">Sign up or log in</h2>
          <a className="account-button primary" href={signInHref("account")}><BattleNetMark /> Continue with Battle.net</a>
          {import.meta.env.DEV && getFlavor() !== "forever" && <DevSignIn onSignedIn={onSignedIn} />}
        </Flex>
      </div>
    </section>
  );
}

//whether there's anything to show: the site has Patreon, or something saved that can always be removed, whatever the
//site or the pledge is up to now. In development it always shows, as the site has no Patreon there
function hasSupporterSection(status: Dragonblight.SupporterStatus | null): boolean {
  if (!status?.signedIn) {
    return false;
  }
  return import.meta.env.DEV || status.patreonAvailable || status.patreonLinked || status.isSupporter || Boolean(status.twitchLogin);
}

//the player's Patreon pledge, and the Twitch channel a supporter is featured with on the home page
function SupporterSection({ ref, status, onChange }: {
  ref: SectionRef;
  status: Dragonblight.SupporterStatus;
  onChange: (status: Dragonblight.SupporterStatus) => void;
}) {
  const saved = status.twitchLogin ?? "";
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [twitchError, setTwitchError] = useState<string | null>(null);

  async function disconnect() {
    if (!confirm("Disconnect Patreon?")) {
      return;
    }
    setError(null);
    setBusy(true);
    try {
      onChange(await supporterClient.disconnectPatreon());
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  async function removeTwitch() {
    setTwitchError(null);
    setBusy(true);
    try {
      onChange(await supporterClient.removeTwitch());
    } catch (e) {
      setTwitchError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  //with neither Patreon nor a pledge there is only the saved channel left to remove
  const showPatreon = import.meta.env.DEV || status.patreonAvailable || status.patreonLinked || status.isSupporter;

  //beside the badge the row is already named Patreon
  //the version Patreon sends the player back to
  const connectUrl = `/api/Supporter/ConnectPatreon?flavor=${getFlavor()}`;
  const twitchUrl = `/api/Supporter/ConnectTwitch?flavor=${getFlavor()}`;
  const showConnectTwitch = status.isSupporter && status.twitchAvailable && !saved;
  let connectLabel = "Connect Patreon";
  if (status.isSupporter) {
    connectLabel = "Connect";
  }

  return (
    <Section ref={ref} title="Supporter">
      {showPatreon && (
        <div className="account-patreon">
          <PatreonState status={status} />
          <div className="account-actions">
            {!status.patreonLinked && status.patreonAvailable && <a className="account-button primary" href={connectUrl}>{connectLabel}</a>}
            {status.patreonLinked && status.patreonReconnect && status.patreonAvailable && <a className="account-button primary" href={connectUrl}>Reconnect</a>}
            {status.patreonLinked && <button type="button" className="account-quiet" disabled={busy} onClick={disconnect}>Disconnect</button>}
          </div>
        </div>
      )}
      {error && <div role="alert" className="account-error">{error}</div>}
      {(showConnectTwitch || saved) && (
        <div className="account-twitch">
          <div className="account-brand">
            <TwitchMark />
            <span className="account-brand-text">
              Twitch
              {saved && <span className="account-state on">{saved}</span>}
            </span>
          </div>
          <div className="account-actions">
            {showConnectTwitch && <a className="account-button" href={twitchUrl}>Connect Twitch</a>}
            {saved && <button type="button" className="account-quiet" disabled={busy} onClick={removeTwitch}>Remove</button>}
          </div>
          {twitchError && <div role="alert" className="account-error">{twitchError}</div>}
        </div>
      )}
    </Section>
  );
}

//the badge for a supporter, Patreon's mark for anyone else, and how the pledge stands
function PatreonState({ status }: { status: Dragonblight.SupporterStatus }) {
  const label = patreonLabel(status);
  if (status.isSupporter) {
    let className = "account-state";
    if (label === "Connected") {
      className += " on";
    }
    return (
      <>
        <img src="/Badges/supporter.png" alt="Supporter of Dragonblight" className="account-badge" />
        <div>
          <div className="account-patreon-name">Patreon</div>
          {label && <div className={className}>{label}</div>}
        </div>
      </>
    );
  }
  //the connect button already says Patreon
  const named = status.patreonLinked || !status.patreonAvailable;
  return (
    <div className="account-brand">
      <PatreonMark />
      <span className="account-brand-text">
        {named && <span>Patreon</span>}
        <span className="account-state">{label}</span>
      </span>
    </div>
  );
}

function patreonLabel(status: Dragonblight.SupporterStatus): string {
  if (!status.patreonLinked && status.patreonAvailable) {
    return "Not connected";
  }
  if (!status.patreonLinked) {
    //only development shows this; elsewhere a site without Patreon says nothing about it
    if (import.meta.env.DEV) {
      return "Not set up";
    }
    return "";
  }
  if (status.patreonReconnect) {
    return "Expired";
  }
  if (status.isSupporter) {
    return "Connected";
  }
  return "Not active";
}

//where match emails go: Battle.net doesn't share the player's address, so they add one and confirm it
function EmailSection({ ref, me, onChange }: {
  ref: SectionRef;
  me: Dragonblight.LfgMeDto;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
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
    <Section ref={ref} title="Email notifications">
      <Flex direction="column" gap="3" className="account-card-body">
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
function AltVisibility({ ref, me, onChange }: {
  ref: SectionRef;
  me: Dragonblight.LfgMeDto;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const [busy, setBusy] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  //the switch is disabled while it saves, which drops the keyboard's place in the list
  const usedSwitch = useRef<Element | null>(null);
  useEffect(() => {
    if (busy === null && document.activeElement === document.body && usedSwitch.current instanceof HTMLElement) {
      usedSwitch.current.focus({ preventScroll: true });
    }
  }, [busy]);

  async function toggle(c: Dragonblight.LfgCharacterDto, shown: boolean) {
    usedSwitch.current = document.activeElement;
    setError(null);
    setBusy(c.id);
    try {
      onChange(await lfgClient.setAltVisibility({ id: c.id, hidden: !shown }));
      forgetAlts();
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
    <Section ref={ref} title="Alt tracking" aside={hiddenCount > 0 && <span className="account-count">{hiddenCount} hidden</span>}>
      {error && <div role="alert" className="account-error">{error}</div>}
      {characters.length === 0 && <div className="account-empty">No characters found.</div>}
      {characters.length > 0 && (
        <ul>
          {characters.map((c) => (
            <li key={c.id}>
              <label className="account-alt">
                <img src={classIcon(c.className)} alt="" className="account-alt-icon" />
                <div className="account-alt-who">
                  <Link to={profileHref(c)} style={{ color: ClassColor.get(c.className) }}>{shownName(c)}</Link>
                  <div>{[c.className, plainRealmName(c.realmName)].filter(Boolean).join(" · ")} ({regionLabel(c.region)})</div>
                </div>
                <span className="account-alt-level">{c.level}</span>
                <Switch color="jade" radius="full" size="2" checked={!c.hiddenFromAlts} disabled={busy === c.id} onCheckedChange={(v) => toggle(c, v)}
                  aria-label={`Show ${shownName(c)} on alt lists`} />
              </label>
            </li>
          ))}
        </ul>
      )}
    </Section>
  );
}

//Forever characters have no realm: their "name-surname" slug is kept in its place
function profileHref(c: Dragonblight.LfgCharacterDto): string {
  if (getFlavor() === "forever") {
    return `/character/${c.region}/${encodeURIComponent(decodeURIComponent(c.realmSlug))}`;
  }
  return `/profile/${c.region}/${c.realmSlug}/${c.name}`;
}

//an account's Forever characters can share a first name, so the surname from the slug goes with it
function shownName(c: Dragonblight.LfgCharacterDto): string {
  if (getFlavor() !== "forever" || c.name.includes(" ")) {
    return c.name;
  }
  const surname = decodeURIComponent(c.realmSlug).split("-")[1] ?? "";
  return `${c.name} ${surname.charAt(0).toUpperCase()}${surname.slice(1)}`.trim();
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
