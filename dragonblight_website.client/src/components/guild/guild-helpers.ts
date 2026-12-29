import { brackets } from "../../helpers/game-flavor";

//The bits the guild page and the guild rankings have in common.

//the flavor's brackets in the order the guild pages list them, with RBG last
export function guildBrackets(): string[] {
  const names = brackets().filter((name) => name !== "rbg");
  return [...names, "rbg"];
}

export function factionName(faction: string | undefined): string {
  if (faction === "HORDE") {
    return "Horde";
  }
  return "Alliance";
}

export function formatNumber(value: number): string {
  return value.toLocaleString("en-US");
}

export function profilePath(region: string, realmSlug: string, name: string): string {
  return `/profile/${region}/${realmSlug}/${encodeURIComponent(name.toLowerCase())}`;
}

export interface GuildSpec {
  className: string;
  specName: string;
}

//the classes whose members are shown, all of them when none is picked. A picked class with specs picked shows only those
export interface GuildFilter {
  classes: string[];
  specs: GuildSpec[];
}

export const emptyGuildFilter: GuildFilter = { classes: [], specs: [] };
