import { GameFlavor } from "../../helpers/game-flavor";

export interface PvpAddon {
  name: string;
  label: string;
  // one sentence, shown like an article excerpt
  summary: string;
  // the addon's page on CurseForge
  url: string;
  // typed in chat to open the addon's options
  command: string;
  // Wowhead icon name
  icon: string;
}

const sArena: PvpAddon = {
  name: "sArena Reloaded",
  label: "Arena frames",
  summary: "Enemy arena frames with cast bars, trinkets, diminishing returns and several layouts to choose from.",
  url: "https://www.curseforge.com/wow/addons/sarena-reloaded",
  command: "/sarena",
  icon: "achievement_arena_3v3_7",
};

const betterBlizzFrames: PvpAddon = {
  name: "BetterBlizzFrames",
  label: "Unit frames",
  summary: "Blizzard's unit frames with aura filtering, party cast bars, class colors and a dark mode.",
  url: "https://www.curseforge.com/wow/addons/betterblizzframes",
  command: "/bbf",
  icon: "ability_warrior_defensivestance",
};

// formerly MiniCC, which its page is still named after
const miniAuras: PvpAddon = {
  name: "MiniAuras",
  label: "CC and defensives",
  summary: "Shows crowd control, defensives and trinkets on your frames, with a warning when your healer is in CC.",
  url: "https://www.curseforge.com/wow/addons/minicc",
  command: "/miniauras",
  icon: "spell_nature_polymorph",
};

const bigDebuffs: PvpAddon = {
  name: "BigDebuffs",
  label: "Bigger CC icons",
  summary: "Enlarges crowd control on raid frames and shows important debuffs over unit frame portraits.",
  url: "https://www.curseforge.com/wow/addons/bigdebuffs",
  command: "/bd",
  icon: "spell_frost_frostnova",
};

const battleGroundEnemies: PvpAddon = {
  name: "BattleGroundEnemiesFixed",
  label: "Battleground enemy frames",
  summary: "Lists the enemy team in battlegrounds, with health for your target, focus and flag carriers.",
  url: "https://www.curseforge.com/wow/addons/battlegroundenemiesfixed",
  command: "/bgef",
  icon: "achievement_bg_winwsg",
};

const spyForever: PvpAddon = {
  name: "Spy Forever",
  label: "Nearby enemy alerts",
  summary: "Lists nearby enemy players and sounds an alert for stealth and anyone on your Kill On Sight list.",
  url: "https://www.curseforge.com/wow/addons/spy-forever",
  command: "/spy config",
  icon: "ability_stealth",
};

const capping: PvpAddon = {
  name: "Capping",
  label: "Battleground timers",
  summary: "Timer bars for battleground base captures, plus bars for your queues and their estimated wait.",
  url: "https://www.curseforge.com/wow/addons/capping-bg-timers",
  command: "/capping",
  icon: "inv_misc_pocketwatch_01",
};

// Each one has a release for that flavor's current client, checked 2026-12-29. Check again before adding
// one: Midnight and Forever closed the combat log to addons, so many older favorites no longer work.
export const pvpAddons: Record<GameFlavor, PvpAddon[]> = {
  retail: [sArena, miniAuras, betterBlizzFrames, capping],
  classic: [sArena, bigDebuffs, betterBlizzFrames, capping],
  forever: [battleGroundEnemies, spyForever, miniAuras, capping],
};
