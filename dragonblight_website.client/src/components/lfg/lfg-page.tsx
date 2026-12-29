import { FormEvent, KeyboardEvent, useCallback, useEffect, useState } from "react";
import { Button, Callout, Flex, Text, TextField } from "@radix-ui/themes";
import { ExitIcon } from "@radix-ui/react-icons";
import { useSearchParams } from "react-router";
import { Dragonblight } from "../../clients/Dragonblight";
import { battleName, bracketLabel, errorMessage, lfgClient, publishMe, signInHref, useLfgCatalog } from "./lfg-helpers";
import { GroupLink } from "./lfg-queue";
import BattleNetMark from "./battle-net-mark";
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
        <p className="lfg-muted">LFG is on retail and MoP Classic.</p>
      </div>
    );
  }

  return (
    <div className="lfg-page" data-accent-color="jade">
      <h1 className="sr-only">Find arena partners</h1>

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
        <div className="lfg-card flex items-center justify-between gap-3 mb-3">
          <span className="lfg-heading">{bracketLabel(found.bracket)} match found</span>
          <GroupLink flavor={found.flavor} groupId={found.groupId} className="lfg-button primary">See the group</GroupLink>
        </div>
      )}

      <div className="lfg-views">
        <Views tab={tab} queued={me?.queue?.length ?? 0} onPick={setTab} />
        <SignInBox me={me} onSignOut={signOut} />
      </div>
      <div role="tabpanel" id="lfg-panel" aria-labelledby={`lfg-tab-${tab}`}>
        {tab === "board" && <LfgBoard catalog={catalog} me={me} onChange={setMe} onMine={() => setTab("mine")} />}
        {tab !== "board" && !me && !error && <Text color="gray">Loading…</Text>}
        {tab !== "board" && me && !me.signedIn && <SignedOut onSignedIn={setMe} />}
        {tab === "mine" && me?.signedIn && <MyLfg me={me} catalog={catalog} onChange={setMe} />}
        {tab === "queue" && me?.signedIn && <MyQueue me={me} catalog={catalog} onChange={setMe} />}
      </div>
    </div>
  );
}

const views = [
  { value: "board", label: "Board" },
  { value: "mine", label: "My LFG" },
  { value: "queue", label: "Queue" },
];

//the page's three tabs as plain text; the left and right arrow keys move between them
function Views({ tab, queued, onPick }: { tab: string; queued: number; onPick: (tab: string) => void }) {
  function move(e: KeyboardEvent) {
    let step = 0;
    if (e.key === "ArrowRight") {
      step = 1;
    }
    if (e.key === "ArrowLeft") {
      step = views.length - 1;
    }
    if (step === 0) {
      return;
    }
    e.preventDefault();
    const next = views[(views.findIndex((v) => v.value === tab) + step) % views.length].value;
    onPick(next);
    document.getElementById(`lfg-tab-${next}`)?.focus();
  }
  return (
    <div className="lfg-tabs" role="tablist" aria-label="LFG" onKeyDown={move}>
      {views.map((v) => {
        const on = v.value === tab;
        let tabIndex = -1;
        if (on) {
          tabIndex = 0;
        }
        return (
          <button key={v.value} id={`lfg-tab-${v.value}`} type="button" role="tab" aria-selected={on} aria-controls="lfg-panel"
            tabIndex={tabIndex} onClick={() => onPick(v.value)}>
            {v.label}
            {v.value === "queue" && queued > 0 && <span className="lfg-count">{queued}</span>}
          </button>
        );
      })}
    </div>
  );
}

function SignInBox({ me, onSignOut }: { me: Dragonblight.LfgMeDto | null; onSignOut: () => void }) {
  if (!me) {
    return null;
  }
  if (!me.signedIn) {
    return (
      <div className="lfg-who">
        <a href={signInHref()} className="lfg-sign-in" aria-label="Sign in with Battle.net">
          <BattleNetMark />
          <span>Sign in<span className="lfg-wide"> with Battle.net</span></span>
        </a>
      </div>
    );
  }
  const name = battleName(me.battleTag);
  return (
    <div className="lfg-who">
      <b>{name}<span className="lfg-wide">{me.battleTag.slice(name.length)}</span></b>
      <button type="button" className="lfg-text-link" onClick={onSignOut} aria-label="Sign out" title="Sign out">
        <span className="lfg-wide">Sign out</span>
        <ExitIcon className="lfg-narrow" width={17} height={17} aria-hidden />
      </button>
    </div>
  );
}

function SignedOut({ onSignedIn }: { onSignedIn: (me: Dragonblight.LfgMeDto) => void }) {
  return (
    <div className="lfg-card mt-3 flex flex-col items-start gap-4">
      <a href={signInHref()} className="lfg-button primary">Sign in with Battle.net</a>
      {import.meta.env.DEV && <DevSignIn onSignedIn={onSignedIn} />}
    </div>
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
      <Text size="1" color="amber">Development only</Text>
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
