import { useCallback, useEffect, useSyncExternalStore } from "react";
import { Dragonblight } from "../../../clients/Dragonblight";

export interface AltRow {
  // realm and name: the same alt in the first answer and in the full one
  key: string;
  alt: Dragonblight.GetAltsResponse;
}

// loading: no rows yet. filling: the rows are there and their pending cells are on the way.
// done: the complete answer. failed: whatever is still missing isn't coming.
export type AltsState = "loading" | "filling" | "done" | "failed";

export interface AltList {
  rows: AltRow[];
  state: AltsState;
}

interface Answer {
  alts: Dragonblight.GetAltsResponse[];
  complete: boolean;
}

const nothingYet: AltList = { rows: [], state: "loading" };

// Every character's list, kept until the page is reloaded.
const lists = new Map<string, AltList>();
const listeners = new Set<() => void>();

// The one character being asked about. Asking about another one cancels it.
let current: { key: string; abort: AbortController; asking: boolean; shown: boolean } | undefined;

function characterKey(region: string, server: string, characterName: string) {
  return `${region}/${server}/${characterName}`.toLowerCase();
}

function save(key: string, list: AltList) {
  lists.set(key, list);
  listeners.forEach((listener) => listener());
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

function toRows(alts: Dragonblight.GetAltsResponse[]): AltRow[] {
  const seen = new Map<string, number>();
  return alts.map((alt) => {
    let key = `${alt.realm}/${alt.name}`.toLowerCase();
    const count = seen.get(key) ?? 0;
    seen.set(key, count + 1);
    if (count > 0) {
      key += `/${count}`;
    }
    return { key, alt };
  });
}

// The new answer in the order already on the screen, with alts it adds at the end.
function mergeRows(shown: AltRow[], answer: AltRow[]): AltRow[] {
  const answered = new Map(answer.map((row) => [row.key, row]));
  const merged: AltRow[] = [];
  for (const { key } of shown) {
    const row = answered.get(key);
    if (row) {
      merged.push(row);
      answered.delete(key);
    }
  }
  return [...merged, ...answered.values()];
}

// wait=false answers at once with what the server has stored: a 202 when it doesn't know the account yet, and
// pending alts when it doesn't know all of them. A server without `wait` sends the complete answer to either.
async function askAlts(server: string, characterName: string, region: string, wait: boolean, priority: RequestPriority, signal: AbortSignal): Promise<Answer> {
  let status = 0;
  const client = new Dragonblight.AltClient(undefined, {
    async fetch(url: RequestInfo, init?: RequestInit) {
      const response = await window.fetch(url, { ...init, signal, priority });
      status = response.status;
      return response;
    },
  });
  const alts = (await client.getAlts(server, characterName, region, wait)) ?? [];
  return { alts, complete: status !== 202 && !alts.some((alt) => alt.pending) };
}

// Makes this the character being asked about, and drops the requests for the one before.
export function selectAlts(region: string, server: string, characterName: string) {
  const key = characterKey(region, server, characterName);
  if (current?.key !== key) {
    current?.abort.abort();
    current = { key, abort: new AbortController(), asking: false, shown: false };
  }
  return current;
}

async function loadAlts(region: string, server: string, characterName: string, priority: RequestPriority) {
  const request = selectAlts(region, server, characterName);
  const { key, abort } = request;
  if (request.asking || lists.get(key)?.state === "done") {
    return;
  }
  request.asking = true;
  try {
    let list = lists.get(key);
    if (!list) {
      const first = await askAlts(server, characterName, region, false, priority, abort.signal);
      list = { rows: toRows(first.alts), state: "done" };
      if (first.complete) {
        save(key, list);
        return;
      }
    }
    const { rows } = list;
    let waiting: AltsState = "loading";
    if (rows.length > 0) {
      waiting = "filling";
    }
    save(key, { rows, state: waiting });
    // The full answer can cost Blizzard's API a request per bracket of every alt, so it is only asked for
    // once somebody looks at the list.
    if (!request.shown) {
      return;
    }
    const full = await askAlts(server, characterName, region, true, "auto", abort.signal);
    let state: AltsState = "failed";
    if (full.complete) {
      state = "done";
    }
    save(key, { rows: mergeRows(rows, toRows(full.alts)), state });
  } catch {
    if (!abort.signal.aborted) {
      save(key, { rows: lists.get(key)?.rows ?? [], state: "failed" });
    }
  } finally {
    request.asking = false;
  }
}

// Asks for what the server already has, before the list is opened. Call it once the page's own data is in; a
// character the visitor has left by then is skipped.
export function prefetchAlts(region: string, server: string, characterName: string) {
  const key = characterKey(region, server, characterName);
  if (current?.key === key && !lists.has(key)) {
    void loadAlts(region, server, characterName, "low");
  }
}

// After the account's hidden characters change, the lists seen before are out of date.
export function forgetAlts() {
  current?.abort.abort();
  current = undefined;
  lists.clear();
}

// A character's alts for a list that is on the screen.
export function useAlts(region: string | undefined, server: string | undefined, characterName: string | undefined): AltList {
  const known = region !== undefined && server !== undefined && characterName !== undefined;
  let key = "";
  if (known) {
    key = characterKey(region, server, characterName);
  }
  const list = useSyncExternalStore(subscribe, useCallback(() => lists.get(key) ?? nothingYet, [key]));

  useEffect(() => {
    if (!known) {
      return;
    }
    const request = selectAlts(region, server, characterName);
    request.shown = true;
    void loadAlts(region, server, characterName, "auto");
    return () => {
      request.shown = false;
    };
  }, [known, region, server, characterName]);

  return list;
}
