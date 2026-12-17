import { FormEvent, ReactNode, useCallback, useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { Badge, Button, Callout, Flex, Switch, Text, TextField } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon } from "../../helpers/classIconHelper";
import { battleName, classColor, errorMessage, lfgClient, publishMe, regionLabel, signInHref, useLfgCatalog } from "../lfg/lfg-helpers";
import { DevSignIn } from "../lfg/lfg-page";
import ProfileIcon from "./profile-icon";
import "../lfg/lfg.css";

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

  //signed in, the page is named after the player's Battle.net name
  let title = "Account";
  if (me?.signedIn) {
    title = battleName(me.battleTag);
  }

  return (
    <div className="lfg-page account-page">
      <header className="account-header">
        {me?.signedIn && <ProfileIcon url={me.avatarUrl} size={56} />}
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
          <Callout.Text>{problem} <button className="underline" onClick={dismiss}>Dismiss</button></Callout.Text>
        </Callout.Root>
      )}
      {error && <Callout.Root color="red" mb="4"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      {!me && !error && <Text color="gray">Loading…</Text>}
      {me && !me.signedIn && <SignedOut onSignedIn={setMe} />}
      {me?.signedIn && (
        <div className="flex flex-col gap-4">
          <ProfileIconSection me={me} catalog={catalog} onChange={setMe} />
          <AltVisibility me={me} catalog={catalog} onChange={setMe} />
          <EmailSection me={me} onChange={setMe} />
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

//picking a profile icon: the portraits of the player's characters
function ProfileIconSection({ me, catalog, onChange }: {
  me: Dragonblight.LfgMeDto;
  catalog: Dragonblight.LfgCatalogDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
}) {
  const [choices, setChoices] = useState<Dragonblight.LfgAvatarChoiceDto[] | null>(null);
  const [loading, setLoading] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function open() {
    setError(null);
    setLoading(true);
    try {
      setChoices(await lfgClient.avatarChoices());
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setLoading(false);
    }
  }

  async function pick(characterId: number) {
    setError(null);
    setBusy(true);
    try {
      onChange(await lfgClient.setAvatar({ id: characterId }));
      setChoices(null);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  let chooseLabel = "Choose a profile icon";
  if (me.avatarUrl) {
    chooseLabel = "Change";
  }
  if (loading) {
    chooseLabel = "Loading portraits…";
  }

  return (
    <Section title="Profile icon">
      <Flex direction="column" gap="3">
        <Flex align="center" gap="3" wrap="wrap">
          <ProfileIcon url={me.avatarUrl} size={56} />
          <div className="flex-1" />
          {!choices && <Button variant="soft" disabled={loading} onClick={open}>{chooseLabel}</Button>}
          {me.avatarUrl && !choices && (
            <Button variant="ghost" color="gray" disabled={busy} onClick={() => pick(0)}>Remove</Button>
          )}
        </Flex>
        {choices && (
          <>
            {choices.length === 0 && <Text size="2" color="gray">Blizzard has no portraits for your characters right now.</Text>}
            <div className="grid grid-cols-[repeat(auto-fill,minmax(76px,1fr))] gap-2">
              {choices.map((c) => {
                let className = "lfg-avatar-choice";
                if (c.avatarUrl === me.avatarUrl) {
                  className += " on";
                }
                return (
                  <button key={c.characterId} type="button" className={className} disabled={busy} onClick={() => pick(c.characterId)}
                    title={c.name} aria-label={`Use ${c.name}'s portrait`}>
                    <img src={c.avatarUrl} alt="" />
                    <span className="truncate" style={{ color: classColor(catalog, c.className) }}>{c.name}</span>
                  </button>
                );
              })}
            </div>
            <Button variant="ghost" color="gray" className="self-start" onClick={() => setChoices(null)}>Cancel</Button>
          </>
        )}
        {error && <Callout.Root color="red" size="1"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      </Flex>
    </Section>
  );
}

function SignedOut({ onSignedIn }: { onSignedIn: (me: Dragonblight.LfgMeDto) => void }) {
  return (
    <section className="lfg-section max-w-xl">
      <Flex direction="column" gap="3" align="start">
        <Text size="4" weight="bold">Sign up or log in</Text>
        <Button size="3" asChild><a href={signInHref("account")}>Continue with Battle.net</a></Button>
        {import.meta.env.DEV && <DevSignIn onSignedIn={onSignedIn} />}
      </Flex>
    </section>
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
  //alphabetical here: this list is about finding a character, not ranking them
  const characters = [...me.characters].sort((a, b) => a.name.localeCompare(b.name));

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
                  <div className="text-xs text-white/50">{c.level} {c.className} · {c.realmName} ({regionLabel(c.region)})</div>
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
