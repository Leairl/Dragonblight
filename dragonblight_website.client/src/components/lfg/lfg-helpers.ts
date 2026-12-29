import { useEffect, useState } from "react";
import { Dragonblight } from "../../clients/Dragonblight";
import { getFlavor } from "../../helpers/game-flavor";

//shared pieces of the LFG pages: labels, the class list from the server, and the composition rules

export const lfgClient = new Dragonblight.LfgClient();

//the Battle.net sign-in; page is where it sends the player back to, LFG or the Account page
export function signInHref(page: "lfg" | "account" = "lfg"): string {
  return `/api/Lfg/BattleNetSignIn?flavor=${getFlavor()}&return=${page}`;
}

//what ?error= can say after a sign-in or connecting Patreon: the server sends a code (see LfgSignInException), so a
//link can't put words of its own on the site
const linkProblems = new Map<string, string>([
  ["sign-in-off", "Battle.net sign-in isn't set up on this site yet."],
  ["sign-in-cancelled", "Battle.net sign-in was cancelled."],
  ["sign-in-expired", "That Battle.net sign-in expired or wasn't started here. Please try again."],
  ["sign-in-unknown", "Battle.net didn't say who you are. Please try again."],
  ["sign-in-failed", "Battle.net sign-in didn't go through. Please try again."],
  ["characters-missing", "You're signed in, but Battle.net didn't list your characters. Sign in again to retry."],
  ["characters-failed", "You're signed in, but your characters couldn't be read from Battle.net. Sign in again to retry."],
  ["patreon", "Couldn't connect Patreon"],
  ["twitch", "Couldn't connect Twitch"],
]);

//null for a code that isn't one of them
export function linkProblem(search: URLSearchParams): string | null {
  return linkProblems.get(search.get("error") ?? "") ?? null;
}

export function bracketLabel(bracket: Dragonblight.LfgBracket | undefined): string {
  if (bracket === Dragonblight.LfgBracket.TwoVsTwo) {
    return "2v2";
  }
  return "3v3";
}

export const roleLabel: Record<string, string> = { Healer: "Healer", Melee: "Melee", Ranged: "Caster / ranged", Tank: "Tank" };

//the player's characters that can post: only max level ones
export function postable(characters: Dragonblight.LfgCharacterDto[], catalog: Dragonblight.LfgCatalogDto | null): Dragonblight.LfgCharacterDto[] {
  const level = catalog?.postingLevel ?? 90;
  return characters.filter((c) => c.level >= level);
}

//how a poster talks in games (LfgPostingService.VoiceOptions)
export const voiceLabels: Record<string, string> = {
  "discord": "Discord",
  "discord-mic": "Discord, mic required",
  "in-game": "In-game voice",
  "none": "No voice",
};

export function regionLabel(region: string | undefined): string {
  return (region ?? "").toUpperCase();
}

//who is signed in, shared by the nav bar, LFG and the Account page so a sign-in or sign-out shows everywhere at once
let sharedMe: Dragonblight.LfgMeDto | null = null;
let sharedMeLoading = false;
const meListeners = new Set<(me: Dragonblight.LfgMeDto) => void>();

//a page that loaded or changed the player's account tells the others
export function publishMe(me: Dragonblight.LfgMeDto) {
  sharedMe = me;
  meListeners.forEach((listener) => listener(me));
}

//the signed-in player, loaded once for the whole page; null until it's known
export function useSharedMe(): Dragonblight.LfgMeDto | null {
  const [me, setMe] = useState<Dragonblight.LfgMeDto | null>(sharedMe);
  useEffect(() => {
    meListeners.add(setMe);
    if (!sharedMe && !sharedMeLoading) {
      sharedMeLoading = true;
      lfgClient.me()
        .then(publishMe)
        .catch(() => undefined)
        .finally(() => {
          sharedMeLoading = false;
        });
    }
    return () => {
      meListeners.delete(setMe);
    };
  }, []);
  return me;
}

//"scary#11450" -> "scary"
export function battleName(battleTag: string): string {
  return battleTag.split("#")[0];
}

//the server's message for a failed request: a problem's detail, or the text it sent
export function errorMessage(error: unknown): string {
  const response = (error as { response?: string })?.response;
  if (typeof response === "string" && response.length > 0) {
    try {
      const parsed = JSON.parse(response);
      if (parsed.detail) {
        return parsed.detail;
      }
      if (parsed.errors) {
        const first = Object.values(parsed.errors as Record<string, string[]>)[0];
        if (first && first.length > 0) {
          return first[0];
        }
      }
      if (parsed.title) {
        return parsed.title;
      }
    } catch {
      return response;
    }
  }
  const status = (error as { status?: number })?.status;
  if (status === 401) {
    return "Sign in with Battle.net first.";
  }
  return "Something went wrong. Please try again.";
}

//the class and spec list for this flavor, loaded once per page load
let catalogPromise: Promise<Dragonblight.LfgCatalogDto> | null = null;
export function useLfgCatalog(): Dragonblight.LfgCatalogDto | null {
  const [catalog, setCatalog] = useState<Dragonblight.LfgCatalogDto | null>(null);
  useEffect(() => {
    if (!catalogPromise) {
      catalogPromise = lfgClient.catalog();
    }
    let live = true;
    catalogPromise
      .then((c) => {
        if (live) {
          setCatalog(c);
        }
      })
      .catch(() => {
        catalogPromise = null;
      });
    return () => {
      live = false;
    };
  }, []);
  return catalog;
}

export function classColor(catalog: Dragonblight.LfgCatalogDto | null, className: string | undefined): string {
  const found = catalog?.classes?.find((c) => c.name === className);
  return found?.color ?? "#E6ECF5";
}

//"3 hours ago"
export function timeAgo(iso: Date | string | undefined): string {
  if (!iso) {
    return "";
  }
  const seconds = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000);
  const units: [number, string][] = [[86400, "day"], [3600, "hour"], [60, "minute"]];
  for (const [size, name] of units) {
    if (seconds >= size) {
      const n = Math.floor(seconds / size);
      let plural = "s";
      if (n === 1) {
        plural = "";
      }
      return `${n} ${name}${plural} ago`;
    }
  }
  return "just now";
}

export const ANY_HEALER = "any-healer";
export const ANY_DPS = "any-dps";
export type SlotKind = "healer" | "dps";

//a composition slot as people read it: "Any healer", "Discipline Priest"
export function slotLabel(slot: string): string {
  if (slot === ANY_HEALER) {
    return "Any healer";
  }
  if (slot === ANY_DPS) {
    return "Any DPS";
  }
  const [cls, spec] = slot.split(":");
  if (!spec) {
    return slot;
  }
  return `${spec} ${cls}`;
}

export function compLabel(comp: string[]): string {
  return comp.map(slotLabel).join(" + ");
}

//a slot's place in the sort: by class, then spec; "any" slots after every named spec
function slotSortKey(slot: string): string {
  if (slot === ANY_HEALER || slot === ANY_DPS) {
    return "~" + slot;
  }
  return slot;
}

//compositions in a steady order, so the same partners sit together: by the first player, then the next
export function sortComps(comps: string[][]): string[][] {
  return [...comps].sort((a, b) => {
    const left = a.map(slotSortKey).join("|");
    const right = b.map(slotSortKey).join("|");
    return left.localeCompare(right);
  });
}

//the players a poster lists beside them, as the server checks it (every group has exactly one healer):
//2v2: a healer lists a DPS, a DPS a healer; 3v3: a healer lists two DPS, a DPS a healer and a DPS
export function slotsFor(bracket: Dragonblight.LfgBracket, role: Dragonblight.LfgRole | undefined): SlotKind[] {
  if (!role) {
    return [];
  }
  const healer = role === Dragonblight.LfgRole.Healer;
  if (bracket === Dragonblight.LfgBracket.TwoVsTwo) {
    if (healer) {
      return ["dps"];
    }
    return ["healer"];
  }
  if (healer) {
    return ["dps", "dps"];
  }
  return ["healer", "dps"];
}

export function slotKind(catalog: Dragonblight.LfgCatalogDto | null, slot: string): SlotKind {
  if (slot === ANY_HEALER) {
    return "healer";
  }
  if (slot === ANY_DPS) {
    return "dps";
  }
  const [cls, spec] = slot.split(":");
  const role = catalog?.classes?.find((c) => c.name === cls)?.specs?.find((s) => s.name === spec)?.role;
  if (role === Dragonblight.LfgRole.Healer) {
    return "healer";
  }
  return "dps";
}

//whether a composition has the shape this role needs in this bracket
export function fitsShape(catalog: Dragonblight.LfgCatalogDto | null, comp: string[], bracket: Dragonblight.LfgBracket, role: Dragonblight.LfgRole | undefined): boolean {
  const want = slotsFor(bracket, role);
  const kinds = comp.map((s) => slotKind(catalog, s));
  if (want.length !== kinds.length) {
    return false;
  }
  const count = (list: SlotKind[], kind: SlotKind) => list.filter((k) => k === kind).length;
  return count(want, "healer") === count(kinds, "healer") && count(want, "dps") === count(kinds, "dps");
}

//the specs of one kind, grouped by class, for the slot pickers; keys are built the way the server builds them
export function specsOfKind(catalog: Dragonblight.LfgCatalogDto | null, kind: SlotKind) {
  const groups: { className: string; specs: { key: string; spec: string }[] }[] = [];
  for (const c of catalog?.classes ?? []) {
    const specs = (c.specs ?? [])
      .filter((s) => (s.role === Dragonblight.LfgRole.Healer) === (kind === "healer"))
      .map((s) => ({ key: `${c.name}:${s.name}`, spec: s.name }));
    if (specs.length > 0) {
      groups.push({ className: c.name, specs });
    }
  }
  return groups;
}
