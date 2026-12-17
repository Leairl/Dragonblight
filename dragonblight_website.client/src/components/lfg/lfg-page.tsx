import { FormEvent, ReactNode, useCallback, useEffect, useState } from "react";
import { Button, Callout, Flex, Tabs, Text, TextField } from "@radix-ui/themes";
import { useSearchParams } from "react-router";
import { DashboardIcon, ListBulletIcon, PersonIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { bracketLabel, errorMessage, lfgClient, publishMe, signInHref, useLfgCatalog } from "./lfg-helpers";
import { GroupLink } from "./lfg-queue";
import LfgBoard from "./lfg-board";
import MyLfg, { MyQueue } from "./my-lfg";
import "./lfg.css";

//LFG: find arena partners in this flavor. Anyone can browse the board; posting needs a Battle.net sign-in.
export default function LfgPage() {
  const catalog = useLfgCatalog();
  const [search, setSearch] = useSearchParams();
  //Battle.net sent the player back with a problem: ?error=<message>; good news comes as ?notice=<message>
  const signInError = search.get("error");
  const notice = search.get("notice");
  const [me, setMe] = useState<Dragonblight.LfgMeDto | null>(null);
  const [tab, setTab] = useState("board");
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

  //while the player is searching or a group waits for them, check back every 15 seconds for news
  const waiting = !!me?.queue?.some((e) => e.status === Dragonblight.LfgQueueStatus.Queued
    || e.groupStatus === Dragonblight.LfgGroupStatus.Proposed);
  useEffect(() => {
    if (!waiting) {
      return;
    }
    const timer = setInterval(() => {
      if (!document.hidden) {
        load();
      }
    }, 15000);
    return () => clearInterval(timer);
  }, [waiting, load]);

  //a group waiting for this player's answer, shown at the top and in the tab title
  const found = me?.queue?.find((e) => e.groupStatus === Dragonblight.LfgGroupStatus.Proposed && !e.accepted);
  useEffect(() => {
    if (!found) {
      return;
    }
    const before = document.title;
    document.title = "Group found! · LFG";
    return () => {
      document.title = before;
    };
  }, [found]);

  async function signOut() {
    setMe(await lfgClient.signOutOfLfg());
  }


  if (catalog && !catalog.available) {
    return (
      <div className="lfg-page">
        <h1 className="lfg-title">Find arena partners</h1>
        <p className="lfg-subtitle">LFG is on retail and MoP Classic.</p>
      </div>
    );
  }

  return (
    <div className="lfg-page lfg-page-tabs">
      <header className="lfg-header">
        <h1 className="lfg-title">Find arena partners</h1>
      </header>

      {signInError && (
        <Callout.Root color="red" mb="4">
          <Callout.Text>
            {signInError} <button className="underline" onClick={() => setSearch({}, { replace: true })}>Dismiss</button>
          </Callout.Text>
        </Callout.Root>
      )}
      {notice && (
        <Callout.Root color="green" mb="4">
          <Callout.Text>
            {notice} <button className="underline" onClick={() => setSearch({}, { replace: true })}>Dismiss</button>
          </Callout.Text>
        </Callout.Root>
      )}
      {error && <Callout.Root color="red" mb="4"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {found && found.groupId && (
        <Callout.Root color="blue" mb="4" variant="surface">
          <Flex align="center" justify="between" gap="3" wrap="wrap">
            <Callout.Text>
              <strong>Group found.</strong> The queue matched you for {bracketLabel(found.bracket)}. The others are waiting
              for you to accept or decline.
            </Callout.Text>
            <Button asChild size="2">
              <GroupLink flavor={found.flavor} groupId={found.groupId}>See the group</GroupLink>
            </Button>
          </Flex>
        </Callout.Root>
      )}

      <Tabs.Root value={tab} onValueChange={setTab}>
        {/* the tabs, with who's signed in at the row's right end */}
        <div className="lfg-tabs-row">
          <Tabs.List>
            <Tabs.Trigger value="board">Board</Tabs.Trigger>
            <Tabs.Trigger value="mine">My LFG</Tabs.Trigger>
            <Tabs.Trigger value="queue">Queue</Tabs.Trigger>
          </Tabs.List>
          <SignInBox me={me} onSignOut={signOut} />
        </div>
        <Tabs.Content value="board" className="pt-4">
          <LfgBoard catalog={catalog} me={me} onChange={setMe} />
        </Tabs.Content>
        <Tabs.Content value="mine" className="pt-4">
          {me && !me.signedIn && <SignedOut onSignedIn={setMe} />}
          {me?.signedIn && <MyLfg me={me} catalog={catalog} onChange={setMe} />}
          {!me && !error && <Text color="gray">Loading…</Text>}
        </Tabs.Content>
        <Tabs.Content value="queue" className="pt-4">
          {me && !me.signedIn && <SignedOut onSignedIn={setMe} />}
          {me?.signedIn && <MyQueue me={me} catalog={catalog} onChange={setMe} />}
          {!me && !error && <Text color="gray">Loading…</Text>}
        </Tabs.Content>
      </Tabs.Root>

      {/* on phones the tabs are also at the bottom of the screen, in reach of a thumb */}
      <nav className="lfg-bottom-tabs" aria-label="LFG sections">
        <BottomTab label="Board" icon={<DashboardIcon />} on={tab === "board"} onClick={() => setTab("board")} />
        <BottomTab label="My LFG" icon={<PersonIcon />} on={tab === "mine"} onClick={() => setTab("mine")} />
        <BottomTab label="Queue" icon={<ListBulletIcon />} on={tab === "queue"} onClick={() => setTab("queue")} />
      </nav>
    </div>
  );
}

function BottomTab({ label, icon, on, onClick }: { label: string; icon: ReactNode; on: boolean; onClick: () => void }) {
  let className = "lfg-bottom-tab";
  if (on) {
    className += " on";
  }
  return (
    <button type="button" className={className} aria-current={on} onClick={onClick}>
      {icon}
      <span>{label}</span>
    </button>
  );
}

//the Battle.net sign-in page, coming back to this flavor's LFG page

function SignInBox({ me, onSignOut }: { me: Dragonblight.LfgMeDto | null; onSignOut: () => void }) {
  if (!me) {
    return null;
  }
  if (!me.signedIn) {
    return <Button asChild><a href={signInHref()}>Sign in with Battle.net</a></Button>;
  }
  return (
    <Flex align="center" gap="3">
      <span className="lfg-online-dot" aria-hidden />
      <Text size="2" color="gray">Signed in as <Text weight="bold" color="gray" highContrast>{me.battleTag}</Text></Text>
      <Button variant="soft" color="gray" size="1" onClick={onSignOut}>Sign out</Button>
    </Flex>
  );
}

function SignedOut({ onSignedIn }: { onSignedIn: (me: Dragonblight.LfgMeDto) => void }) {
  return (
    <Flex direction="column" gap="3" align="start">
      <Button asChild><a href={signInHref()}>Sign in with Battle.net</a></Button>
      {import.meta.env.DEV && <DevSignIn onSignedIn={onSignedIn} />}
    </Flex>
  );
}

//only on the local dev server: sign in as a made-up player, without Battle.net
export function DevSignIn({ onSignedIn }: { onSignedIn: (me: Dragonblight.LfgMeDto) => void }) {
  const [battleTag, setBattleTag] = useState("Tester#1234");
  const [characterName, setCharacterName] = useState("");
  const [realm, setRealm] = useState("");
  const [region, setRegion] = useState("us");
  const [error, setError] = useState<string | null>(null);
  async function submit(e: FormEvent) {
    e.preventDefault();
    try {
      onSignedIn(await lfgClient.devSignIn({ battleTag, characterName: characterName || undefined, realm: realm || undefined, region }));
    } catch (err) {
      setError(errorMessage(err));
    }
  }
  return (
    <form onSubmit={submit} className="lfg-dev-signin">
      <Text size="1" color="amber">Development only: sign in without Battle.net, with one real character read from Blizzard</Text>
      <Flex gap="2" mt="2" wrap="wrap">
        <TextField.Root size="1" value={battleTag} onChange={(e) => setBattleTag(e.target.value)} aria-label="Test BattleTag" />
        <TextField.Root size="1" value={characterName} onChange={(e) => setCharacterName(e.target.value)} placeholder="Character" aria-label="Character name" />
        <TextField.Root size="1" value={realm} onChange={(e) => setRealm(e.target.value)} placeholder="Realm" aria-label="Realm" />
        <TextField.Root size="1" className="w-14" value={region} onChange={(e) => setRegion(e.target.value)} aria-label="Region" />
        <Button size="1" variant="soft" color="amber" type="submit">Sign in as test player</Button>
      </Flex>
      {error && <Text size="1" color="red">{error}</Text>}
    </form>
  );
}
