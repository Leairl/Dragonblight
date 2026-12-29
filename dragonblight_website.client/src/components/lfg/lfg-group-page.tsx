import { FormEvent, useCallback, useEffect, useRef, useState } from "react";
import { Link, useParams } from "react-router";
import { Callout, Text } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { bracketLabel, classColor, errorMessage, lfgClient, timeAgo, useLfgCatalog } from "./lfg-helpers";
import { Character } from "./posting-table";
import { CopyBattleTag } from "./posting-parts";
import "./lfg.css";

//one group the queue found: who's in it and accepting it, then the members' BattleTags and chat
export default function LfgGroupPage() {
  const { id } = useParams();
  const groupId = Number(id);
  const catalog = useLfgCatalog();
  const [group, setGroup] = useState<Dragonblight.LfgGroupDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(() => {
    lfgClient.group(groupId)
      .then((g) => {
        setGroup(g);
        setError(null);
      })
      .catch((e) => setError(errorMessage(e)));
  }, [groupId]);
  useEffect(load, [load]);

  //while it waits for answers, watch for the others accepting
  const status = group?.status;
  useEffect(() => {
    if (status !== Dragonblight.LfgGroupStatus.Proposed) {
      return;
    }
    const timer = setInterval(() => {
      if (!document.hidden) {
        load();
      }
    }, 5000);
    return () => clearInterval(timer);
  }, [status, load]);

  async function act(run: () => Promise<Dragonblight.LfgGroupDto>) {
    setBusy(true);
    try {
      setGroup(await run());
      setError(null);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  }

  function respond(accept: boolean) {
    if (!accept && !confirm("Decline this group? The others go back into the queue, and you leave it.")) {
      return;
    }
    act(() => lfgClient.respondToGroup({ groupId, accept }));
  }

  function close() {
    if (!confirm("Close this group? It ends for everyone, and you can all queue again.")) {
      return;
    }
    act(() => lfgClient.closeGroup({ id: groupId }));
  }

  if (error && !group) {
    return (
      <div className="lfg-page">
        <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>
        <Link to="/lfg" className="lfg-text-link mt-3 inline-block">Back to LFG</Link>
      </div>
    );
  }
  if (!group) {
    return <div className="lfg-page"><Text color="gray">Loading group…</Text></div>;
  }

  const me = group.members.find((m) => m.isMe);
  const proposed = group.status === Dragonblight.LfgGroupStatus.Proposed;
  const closed = group.status === Dragonblight.LfgGroupStatus.Disbanded;
  //the chat opens once everyone has accepted, and a closed group keeps it readable
  const hasChat = group.status === Dragonblight.LfgGroupStatus.Formed || !!group.formedAt;
  let layoutClass = "";
  if (hasChat) {
    layoutClass = "grid gap-4 items-start lg:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)]";
  }

  return (
    <div className="lfg-page" data-accent-color="jade">
      <Link to="/lfg" className="lfg-text-link">← LFG</Link>
      <header className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 mt-1 mb-3.5">
        <div>
          <h1 className="lfg-title">{groupTitle(group)}</h1>
          {closed && group.closedReason && <p className="lfg-muted">{group.closedReason}</p>}
        </div>
        <div className="flex gap-2">
          {proposed && me && !me.accepted && (
            <>
              <button type="button" className="lfg-button" disabled={busy} onClick={() => respond(false)}>Decline</button>
              <button type="button" className="lfg-button primary" disabled={busy} onClick={() => respond(true)}>Accept</button>
            </>
          )}
          {/* before accepting, Decline is the same thing */}
          {!closed && (!proposed || !me || me.accepted) && (
            <button type="button" className="lfg-button" disabled={busy} onClick={close}>Close group</button>
          )}
        </div>
      </header>

      {error && <Callout.Root color="red" mb="4"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      <div className={layoutClass}>
        <div className="lfg-table-box">
          <div className="lfg-members">
            {group.members.map((m, i) => <Member key={i} member={m} group={group} catalog={catalog} />)}
          </div>
        </div>
        {hasChat && <Chat group={group} />}
      </div>
    </div>
  );
}

function Member({ member: m, group, catalog }: {
  member: Dragonblight.LfgGroupMemberDto;
  group: Dragonblight.LfgGroupDto;
  catalog: Dragonblight.LfgCatalogDto | null;
}) {
  let rating = "–";
  if (m.rating) {
    rating = String(m.rating);
  }
  return (
    <div className="lfg-row">
      <Character className={m.className} spec={m.spec} realm={m.realmName} region={group.region}
        name={(
          <Link to={`/profile/${group.region}/${m.realmSlug}/${m.characterName}`} className="lfg-name"
            style={{ color: classColor(catalog, m.className) }}>
            {m.characterName}
          </Link>
        )} />
      <div className="lfg-cell-3v3"><b className="lfg-number">{rating}</b></div>
      <div className="lfg-cell-end">
        {m.battleTag && <CopyBattleTag battleTag={m.battleTag} />}
        {!m.battleTag && <MemberStatus member={m} group={group} />}
      </div>
    </div>
  );
}

function MemberStatus({ member, group }: { member: Dragonblight.LfgGroupMemberDto; group: Dragonblight.LfgGroupDto }) {
  if (group.status === Dragonblight.LfgGroupStatus.Proposed) {
    if (member.accepted) {
      return <span className="lfg-status on">Accepted</span>;
    }
    if (!member.isMe) {
      return <span className="lfg-status">Waiting</span>;
    }
  }
  if (member.isMe) {
    return <span className="lfg-status you">You</span>;
  }
  return null;
}

//the members' chat, once everyone accepted; new messages are fetched every few seconds while the group is open
function Chat({ group }: { group: Dragonblight.LfgGroupDto }) {
  const [messages, setMessages] = useState<Dragonblight.LfgGroupMessageDto[]>([]);
  const [body, setBody] = useState("");
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const listRef = useRef<HTMLDivElement>(null);
  const open = group.status === Dragonblight.LfgGroupStatus.Formed;

  const load = useCallback(() => {
    lfgClient.groupMessages(group.id).then(setMessages).catch(() => undefined);
  }, [group.id]);

  useEffect(() => {
    load();
    if (!open) {
      return;
    }
    const timer = setInterval(() => {
      if (!document.hidden) {
        load();
      }
    }, 8000);
    return () => clearInterval(timer);
  }, [open, load]);

  //the newest message in view; a long chat keeps the same length, as only its last messages are fetched
  const newestId = messages[messages.length - 1]?.id;
  useEffect(() => {
    const list = listRef.current;
    if (list) {
      list.scrollTop = list.scrollHeight;
    }
  }, [newestId]);

  async function send(e: FormEvent) {
    e.preventDefault();
    if (!body.trim()) {
      return;
    }
    setError(null);
    setSending(true);
    try {
      setMessages(await lfgClient.postGroupMessage({ groupId: group.id, body }));
      setBody("");
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSending(false);
    }
  }

  return (
    <section className="lfg-card" aria-label="Chat">
      <div ref={listRef} className="lfg-chat">
        {messages.length === 0 && <span className="lfg-muted">No messages yet</span>}
        {messages.map((m) => {
          let className = "lfg-chat-message";
          if (m.mine) {
            className += " lfg-chat-mine";
          }
          return (
            <div key={m.id} className={className}>
              <div className="lfg-muted">{m.authorName} · {timeAgo(m.createdAt)}</div>
              <p>{m.body}</p>
            </div>
          );
        })}
      </div>
      {open && (
        <form onSubmit={send} className="lfg-chat-form">
          <textarea className="lfg-input" rows={1} maxLength={2000} placeholder="Message your group" aria-label="Message your group" value={body}
            onChange={(e) => setBody(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter" && !e.shiftKey) {
                e.preventDefault();
                e.currentTarget.form?.requestSubmit();
              }
            }} />
          <button type="submit" className="lfg-button primary" disabled={sending || !body.trim()}>Send</button>
        </form>
      )}
      {error && <Text as="p" size="2" color="red" mt="2">{error}</Text>}
    </section>
  );
}

function groupTitle(group: Dragonblight.LfgGroupDto): string {
  const bracket = bracketLabel(group.bracket);
  if (group.status === Dragonblight.LfgGroupStatus.Proposed) {
    return `${bracket} match found`;
  }
  if (group.status === Dragonblight.LfgGroupStatus.Formed) {
    return `Your ${bracket} team`;
  }
  return `${bracket} group closed`;
}
