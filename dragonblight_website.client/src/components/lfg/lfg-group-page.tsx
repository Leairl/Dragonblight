import { CSSProperties, FormEvent, useCallback, useEffect, useRef, useState } from "react";
import { Link, useParams } from "react-router";
import { Badge, Button, Callout, Flex, Text, TextArea, TextField, Tooltip } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { bracketLabel, classColor, errorMessage, lfgClient, regionLabel, timeAgo, useLfgCatalog } from "./lfg-helpers";
import "./lfg.css";

//one group the queue found: who's in it and accepting it, then the members' BattleTags, chat and Discord invite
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
        <Link to="/lfg" className="underline text-sm mt-3 inline-block">Back to LFG</Link>
      </div>
    );
  }
  if (!group) {
    return <div className="lfg-page"><Text color="gray">Loading group…</Text></div>;
  }

  const me = group.members.find((m) => m.isMe);
  const formed = group.status === Dragonblight.LfgGroupStatus.Formed;

  return (
    <div className="lfg-page">
      <Link to="/lfg" className="text-sm text-white/50 hover:text-white">← LFG</Link>
      <header className="lfg-header mt-2">
        <div>
          <h1 className="lfg-title flex items-center gap-3">
            <span className="lfg-bracket">{bracketLabel(group.bracket)}</span>
            {groupTitle(group.status)}
          </h1>
          <p className="lfg-subtitle">{regionLabel(group.region)} · matched {timeAgo(group.createdAt)}</p>
        </div>
        <Flex align="center" gap="3">
          <StatusBadge group={group} />
          {group.status !== Dragonblight.LfgGroupStatus.Disbanded && (
            <Button variant="soft" color="gray" disabled={busy} onClick={close}>Close group</Button>
          )}
        </Flex>
      </header>

      {error && <Callout.Root color="red" mb="4"><Callout.Text>{error}</Callout.Text></Callout.Root>}

      {group.status === Dragonblight.LfgGroupStatus.Proposed && me && (
        <Callout.Root color="blue" mb="4">
          <Callout.Text>
            {me.accepted && "You accepted. Waiting for the others; this page updates on its own."}
            {!me.accepted && "The queue matched you with these players. The group waits until everyone accepts; if anyone declines, the others go back into the queue."}
          </Callout.Text>
          {!me.accepted && (
            <Flex gap="2" mt="2">
              <Button disabled={busy} onClick={() => respond(true)}>Accept</Button>
              <Button disabled={busy} variant="soft" color="gray" onClick={() => respond(false)}>Decline</Button>
            </Flex>
          )}
        </Callout.Root>
      )}
      {group.status === Dragonblight.LfgGroupStatus.Disbanded && (
        <Callout.Root color="gray" mb="4">
          <Callout.Text>
            This group is closed{group.closedReason && <> ({group.closedReason})</>}. <Link className="underline" to="/lfg">Back to LFG</Link>
          </Callout.Text>
        </Callout.Root>
      )}

      <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)] items-start">
        <Flex direction="column" gap="4" className="min-w-0">
          <section className="lfg-section">
            <h2 className="lfg-section-title mb-3">Players</h2>
            <div className="lfg-list">
              {group.members.map((m, i) => <Member key={i} member={m} group={group} catalog={catalog} />)}
            </div>
            {!formed && group.status === Dragonblight.LfgGroupStatus.Proposed && (
              <Text as="p" size="1" color="gray" mt="2">BattleTags show here once everyone has accepted.</Text>
            )}
          </section>
          {formed && <DiscordSection group={group} onChange={setGroup} />}
        </Flex>
        <Chat group={group} />
      </div>
    </div>
  );
}

function StatusBadge({ group }: { group: Dragonblight.LfgGroupDto }) {
  if (group.status === Dragonblight.LfgGroupStatus.Proposed) {
    return <Badge size="2" color="blue" variant="soft">Waiting for everyone to accept</Badge>;
  }
  if (group.status === Dragonblight.LfgGroupStatus.Formed) {
    return <Badge size="2" color="green" variant="soft">Formed</Badge>;
  }
  return <Badge size="2" color="gray" variant="soft">Closed</Badge>;
}

function Member({ member: m, group, catalog }: {
  member: Dragonblight.LfgGroupMemberDto;
  group: Dragonblight.LfgGroupDto;
  catalog: Dragonblight.LfgCatalogDto | null;
}) {
  const color = classColor(catalog, m.className);
  const style = { "--class-color": color } as CSSProperties;
  let rating = "Unrated";
  if (m.rating) {
    rating = String(m.rating);
  }
  return (
    <div className="lfg-row flex items-center gap-3 px-4 py-3" style={style}>
      <img className="lfg-spec-icon" src={specIcon(m.className, m.spec)} alt="" loading="lazy"
        onError={(e) => { e.currentTarget.src = classIcon(m.className); }} />
      <div className="min-w-0 flex-1">
        <Flex align="center" gap="2">
          <Link to={`/profile/${group.region}/${m.realmSlug}/${m.characterName}`} className="font-semibold truncate hover:underline" style={{ color }}>
            {m.characterName}
          </Link>
          {m.isMe && <Text size="1" color="gray">(you)</Text>}
        </Flex>
        <div className="text-[13px] text-white/60">{m.spec} {m.className} <span className="text-white/40">{m.realmName}</span></div>
        {m.battleTag && <BattleTag tag={m.battleTag} />}
      </div>
      <div className="text-right">
        <div className="text-lg font-bold tabular-nums leading-tight">{rating}</div>
        {group.status === Dragonblight.LfgGroupStatus.Proposed && m.accepted && <Badge color="green" variant="soft">Accepted</Badge>}
        {group.status === Dragonblight.LfgGroupStatus.Proposed && !m.accepted && <Badge color="gray" variant="soft">Waiting</Badge>}
      </div>
    </div>
  );
}

function BattleTag({ tag }: { tag: string }) {
  const [copied, setCopied] = useState(false);
  let tip = "Copy BattleTag";
  if (copied) {
    tip = "Copied";
  }
  return (
    <Tooltip content={tip}>
      <button type="button" className="lfg-battletag mt-1" onClick={() => {
        navigator.clipboard?.writeText(tag).then(() => setCopied(true)).catch(() => setCopied(false));
      }}>
        {tag}
      </button>
    </Tooltip>
  );
}

//any member shares the group's Discord invite
function DiscordSection({ group, onChange }: { group: Dragonblight.LfgGroupDto; onChange: (g: Dragonblight.LfgGroupDto) => void }) {
  const [invite, setInvite] = useState(group.discordInviteUrl ?? "");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function save(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaving(true);
    try {
      onChange(await lfgClient.setGroupDiscord({ groupId: group.id, inviteUrl: invite || undefined }));
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setSaving(false);
    }
  }

  let saveLabel = "Save";
  if (saving) {
    saveLabel = "Saving…";
  }
  return (
    <section className="lfg-section">
      <h2 className="lfg-section-title mb-3">Discord</h2>
      <Flex direction="column" gap="3">
        {group.discordInviteUrl && (
          <a href={group.discordInviteUrl} target="_blank" rel="noopener noreferrer" className="text-sm text-[#8fb7ff] hover:underline break-all">
            {group.discordInviteUrl} ↗
          </a>
        )}
        {!group.discordInviteUrl && <Text size="2" color="gray">No invite yet.</Text>}
        <form onSubmit={save}>
          <Flex gap="2" wrap="wrap">
            <TextField.Root className="flex-1 min-w-48" placeholder="https://discord.gg/…" maxLength={200} value={invite}
              onChange={(e) => setInvite(e.target.value)} aria-label="Discord invite" />
            <Button type="submit" variant="soft" disabled={saving}>{saveLabel}</Button>
          </Flex>
        </form>
        {error && <Callout.Root color="red" size="1"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      </Flex>
    </section>
  );
}

//the members' chat, once everyone accepted; new messages are fetched every few seconds while the group is open
function Chat({ group }: { group: Dragonblight.LfgGroupDto }) {
  const [messages, setMessages] = useState<Dragonblight.LfgGroupMessageDto[]>([]);
  const [body, setBody] = useState("");
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const listRef = useRef<HTMLDivElement>(null);
  //a closed group keeps its chat readable if it ever formed
  const readable = group.status === Dragonblight.LfgGroupStatus.Formed || !!group.formedAt;
  const open = group.status === Dragonblight.LfgGroupStatus.Formed;

  const load = useCallback(() => {
    lfgClient.groupMessages(group.id).then(setMessages).catch(() => undefined);
  }, [group.id]);

  useEffect(() => {
    if (!readable) {
      return;
    }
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
  }, [readable, open, load]);

  //the newest message in view
  useEffect(() => {
    const list = listRef.current;
    if (list) {
      list.scrollTop = list.scrollHeight;
    }
  }, [messages.length]);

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

  if (!readable) {
    return (
      <section className="lfg-section">
        <h2 className="lfg-section-title mb-3">Chat</h2>
        <Text size="2" color="gray">The group chat opens once everyone has accepted.</Text>
      </section>
    );
  }

  return (
    <section className="lfg-section lg:sticky lg:top-24">
      <h2 className="lfg-section-title mb-3">Chat</h2>
      <div ref={listRef} className="lfg-chat">
        {messages.length === 0 && <Text size="2" color="gray">No messages yet.</Text>}
        {messages.map((m) => {
          let className = "lfg-chat-message";
          if (m.mine) {
            className += " lfg-chat-mine";
          }
          return (
            <div key={m.id} className={className}>
              <div className="text-[11px] text-white/45">{m.authorName} · {timeAgo(m.createdAt)}</div>
              <div className="text-sm whitespace-pre-wrap break-words">{m.body}</div>
            </div>
          );
        })}
      </div>
      {open && (
        <form onSubmit={send} className="mt-3">
          <Flex direction="column" gap="2">
            <TextArea rows={2} maxLength={2000} placeholder="Message your group…" value={body}
              onChange={(e) => setBody(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === "Enter" && !e.shiftKey) {
                  e.preventDefault();
                  e.currentTarget.form?.requestSubmit();
                }
              }} />
            {error && <Text size="1" color="red">{error}</Text>}
            <Button type="submit" className="self-end" disabled={sending || !body.trim()}>Send</Button>
          </Flex>
        </form>
      )}
    </section>
  );
}

function groupTitle(status: Dragonblight.LfgGroupStatus): string {
  if (status === Dragonblight.LfgGroupStatus.Proposed) {
    return "Match found";
  }
  if (status === Dragonblight.LfgGroupStatus.Formed) {
    return "Your team";
  }
  return "Closed group";
}
