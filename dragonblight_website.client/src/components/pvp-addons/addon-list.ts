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

export interface AddonSection {
  name: string;
  // each with the versions of the game it has a current release for
  addons: (PvpAddon & { flavors: GameFlavor[] })[];
}

// Shown on the page with every addon. Set it to today after checking or changing the list below.
export const addonsUpdated = "2026-12-29";

export const addonSections: AddonSection[] = [
  {
    name: "Arena",
    addons: [
      {
        name: "sArena Reloaded",
        label: "Arena frames",
        summary: "Enemy arena frames with cast bars, trinkets, diminishing returns and several layouts to choose from.",
        url: "https://www.curseforge.com/wow/addons/sarena-reloaded",
        command: "/sarena",
        icon: "achievement_arena_3v3_7",
        flavors: ["retail", "classic"],
      },
      {
        name: "SweepyBoop's PvP Helper",
        label: "Arena toolkit",
        summary: "Adds enemy burst icons, healer CC alerts, stun DR and queue timers to the default arena frames.",
        url: "https://www.curseforge.com/wow/addons/sweepyboops-pvp-helper",
        command: "/sb",
        icon: "ability_warrior_offensivestance",
        flavors: ["retail", "classic"],
      },
      {
        name: "Gladdy",
        label: "Modular arena frames",
        summary: "Arena frames built from modules for auras, cast bars and announcements, so you show only what you need.",
        url: "https://www.curseforge.com/wow/addons/gladdy-classic",
        command: "/gladdy ui",
        icon: "achievement_arena_5v5_7",
        flavors: ["classic"],
      },
      {
        name: "Arena Core",
        label: "Arena frames",
        summary: "Replaces the enemy arena frames with trinkets, DRs, cast bars and debuffs, so one glance covers a team.",
        url: "https://www.curseforge.com/wow/addons/arenacore",
        command: "/arena",
        icon: "achievement_arena_3v3_5",
        flavors: ["retail"],
      },
    ],
  },
  {
    name: "Battlegrounds",
    addons: [
      {
        name: "Battleground Win Conditions",
        label: "Win conditions",
        summary: "Works out in real time which bases or flags your team needs to win, so you know where to go.",
        url: "https://www.curseforge.com/wow/addons/battleground-win-conditions",
        command: "/bgwc",
        icon: "achievement_bg_winab",
        flavors: ["retail"],
      },
      {
        name: "BattleGroundEnemiesFixed",
        label: "Enemy team list",
        summary: "Lists the enemy team in battlegrounds, with health for your target, focus and flag carriers.",
        url: "https://www.curseforge.com/wow/addons/battlegroundenemiesfixed",
        command: "/bgef",
        icon: "achievement_bg_winwsg",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "Capping",
        label: "Battleground timers",
        summary: "Timer bars for battleground base captures, plus bars for your queues and their estimated wait.",
        url: "https://www.curseforge.com/wow/addons/capping-bg-timers",
        command: "/capping",
        icon: "inv_misc_pocketwatch_01",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "Peralex BG",
        label: "BG enemy frames",
        summary: "Shows enemy players in frames you can click to target, with healers marked and damage listed.",
        url: "https://www.curseforge.com/wow/addons/peralex-bg",
        command: "/pbg",
        icon: "achievement_bg_winav",
        flavors: ["retail", "forever"],
      },
      {
        name: "Spy Forever",
        label: "Nearby enemy alerts",
        summary: "Lists nearby enemy players and sounds an alert for stealth and anyone on your Kill On Sight list.",
        url: "https://www.curseforge.com/wow/addons/spy-forever",
        command: "/spy config",
        icon: "ability_stealth",
        flavors: ["forever"],
      },
      {
        name: "Warlords Forever",
        label: "World PvP companion",
        summary: "Tracks world PvP kills and deaths and marks enemy healers, so your group knows who to focus first.",
        url: "https://www.curseforge.com/wow/addons/warlords-forever",
        command: "/wl options",
        icon: "ability_warrior_rallyingcry",
        flavors: ["forever"],
      },
    ],
  },
  {
    name: "Crowd control and auras",
    addons: [
      {
        name: "MiniAuras",
        label: "CC and defensives",
        summary: "Shows crowd control, defensives and trinkets on your frames, with a warning when your healer is in CC.",
        url: "https://www.curseforge.com/wow/addons/minicc",
        command: "/miniauras",
        icon: "spell_nature_polymorph",
        flavors: ["retail", "forever"],
      },
      {
        name: "Shackled",
        label: "Enemy CC cooldowns",
        summary: "Times enemy crowd control after it lands on your team in arena, so you know when it is ready again.",
        url: "https://www.curseforge.com/wow/addons/shackled",
        command: "/shackled",
        icon: "spell_frost_chainsofice",
        flavors: ["retail"],
      },
      {
        name: "BigDebuffs",
        label: "Bigger CC icons",
        summary: "Enlarges crowd control on raid frames and shows important debuffs over unit frame portraits.",
        url: "https://www.curseforge.com/wow/addons/bigdebuffs",
        command: "/bd",
        icon: "spell_frost_frostnova",
        flavors: ["classic"],
      },
      {
        name: "WeakAuras",
        label: "Custom alerts",
        summary: "Builds custom icons and alerts for buffs, debuffs and cooldowns, so you react to key moments sooner.",
        url: "https://www.curseforge.com/wow/addons/weakauras-2",
        command: "/wa",
        icon: "spell_nature_wispsplode",
        flavors: ["classic"],
      },
      {
        name: "Reflex",
        label: "Proc alerts",
        summary: "Plays visual and sound alerts for buffs and procs, so you do not miss a burst window.",
        url: "https://www.curseforge.com/wow/addons/reflex",
        command: "/rx",
        icon: "spell_arcane_arcane04",
        flavors: ["forever"],
      },
    ],
  },
  {
    name: "Cooldown tracking",
    addons: [
      {
        name: "TargetedSpells",
        label: "Incoming spell icons",
        summary: "Shows icons for spells being cast at you or your party, so you can time defensives in arena.",
        url: "https://www.curseforge.com/wow/addons/targetedspells",
        command: "",
        icon: "spell_shadow_shadowbolt",
        flavors: ["retail", "forever"],
      },
      {
        name: "OmniCD",
        label: "Party cooldowns",
        summary: "Tracks party cooldowns and interrupts beside your frames, so you can trade defensives in turn.",
        url: "https://www.curseforge.com/wow/addons/omnicd",
        command: "/omnicd",
        icon: "inv_misc_pocketwatch_03",
        flavors: ["classic"],
      },
      {
        name: "tullaCTC",
        label: "Cooldown numbers",
        summary: "Styles the countdown numbers on your cooldowns, so you can see when a kick or trinket is nearly ready.",
        url: "https://www.curseforge.com/wow/addons/tullactc",
        command: "/tullactc",
        icon: "spell_nature_timestop",
        flavors: ["classic", "forever"],
      },
    ],
  },
  {
    name: "Unit frames",
    addons: [
      {
        name: "BetterBlizzFrames",
        label: "Unit frames",
        summary: "Blizzard's unit frames with aura filtering, party cast bars, class colors and a dark mode.",
        url: "https://www.curseforge.com/wow/addons/betterblizzframes",
        command: "/bbf",
        icon: "ability_warrior_defensivestance",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "MiniOvershields",
        label: "Absorb shields",
        summary: "Shows absorbs that go past full health on unit frames, so you can see how much shield is left to break.",
        url: "https://www.curseforge.com/wow/addons/miniovershields",
        command: "/miniovershields",
        icon: "spell_holy_powerwordshield",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "MiniRangeFader",
        label: "Range transparency",
        summary: "Sets how faded out of range party and raid frames look, so healers can still read them.",
        url: "https://www.curseforge.com/wow/addons/minirangefader",
        command: "/minirangefader",
        icon: "spell_magic_lesserinvisibilty",
        flavors: ["retail", "forever"],
      },
      {
        name: "RaidFrameSettings",
        label: "Default frame tweaks",
        summary: "Adjusts Blizzard's raid, party and arena frames, so names, auras and range are easier to read.",
        url: "https://www.curseforge.com/wow/addons/raid-frame-settings",
        command: "/rfs",
        icon: "inv_misc_wrench_01",
        flavors: ["retail", "forever"],
      },
    ],
  },
  {
    name: "Nameplates",
    addons: [
      {
        name: "BetterBlizzPlates",
        label: "Nameplates",
        summary: "Blizzard's nameplates with totem icons, target markers and other options for spotting who matters.",
        url: "https://www.curseforge.com/wow/addons/betterblizzplates",
        command: "/bbp",
        icon: "ability_hunter_markedfordeath",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "MiniMarkers",
        label: "Teammate markers",
        summary: "Puts class, spec or role icons above teammates' nameplates, so you can find your healer in a fight.",
        url: "https://www.curseforge.com/wow/addons/minimarkers",
        command: "/minimarkers",
        icon: "ability_hunter_snipershot",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "ArenaDR Nameplates",
        label: "DR on nameplates",
        summary: "Shows arena diminishing returns on enemy nameplates, so you know when crowd control will be shortened.",
        url: "https://www.curseforge.com/wow/addons/arena-dr-nameplates",
        command: "/arenadr",
        icon: "spell_frost_stun",
        flavors: ["retail"],
      },
    ],
  },
  {
    name: "Keybinds and casting",
    addons: [
      {
        name: "MiniPressRelease",
        label: "Press and release",
        summary: "Fires abilities on both key press and release, giving you two chances to land a kick as CC ends.",
        url: "https://www.curseforge.com/wow/addons/minipressrelease",
        command: "/minipressrelease",
        icon: "ability_kick",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "tullaRange",
        label: "Out of range colors",
        summary: "Turns action buttons red when the target is out of range, so you do not waste a press.",
        url: "https://www.curseforge.com/wow/addons/tullarange",
        command: "/tullarange",
        icon: "ability_marksmanship",
        flavors: ["retail", "classic", "forever"],
      },
    ],
  },
  {
    name: "Macros and targeting",
    addons: [
      {
        name: "FrameSort",
        label: "Frame sorting",
        summary: "Sorts party and arena frames in a fixed order, so targeting keys and macros hit the right player.",
        url: "https://www.curseforge.com/wow/addons/framesort",
        command: "/fs",
        icon: "inv_misc_grouplooking",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "MiniTabTarget",
        label: "Player tab target",
        summary: "Makes Tab pick only enemy players in PvP, so pets and totems stop stealing your target.",
        url: "https://www.curseforge.com/wow/addons/minitabtarget",
        command: "/minitabtarget",
        icon: "ability_hunter_mastermarksman",
        flavors: ["retail", "classic", "forever"],
      },
    ],
  },
  {
    name: "UI styling",
    addons: [
      {
        name: "Bartender4",
        label: "Action bars",
        summary: "Action bars that swap by stance, stealth or macro condition, so each form has its own PvP binds.",
        url: "https://www.curseforge.com/wow/addons/bartender4",
        command: "/bt",
        icon: "inv_misc_enggizmos_30",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "Masque",
        label: "Button skins",
        summary: "Reskins action buttons and aura icons, so your bars stay clean and easy to read in a fight.",
        url: "https://www.curseforge.com/wow/addons/masque",
        command: "/msq",
        icon: "inv_misc_gem_pearl_05",
        flavors: ["retail", "classic", "forever"],
      },
    ],
  },
  {
    name: "Match history and logs",
    addons: [
      {
        name: "SimpleCombatLogger",
        label: "Automatic combat log",
        summary: "Starts and stops combat logging as you enter and leave arenas, ready for log review apps.",
        url: "https://www.curseforge.com/wow/addons/simplecombatlogger",
        command: "/scl",
        icon: "inv_misc_note_01",
        flavors: ["retail"],
      },
      {
        name: "ArenaAnalytics",
        label: "Match history",
        summary: "Saves each arena match with comps, rating, MMR and first death, so you can see what you lose to.",
        url: "https://www.curseforge.com/wow/addons/arena-analytics",
        command: "/aa",
        icon: "inv_misc_book_09",
        flavors: ["retail", "classic"],
      },
      {
        name: "ArenaCoach",
        label: "Automatic logging",
        summary: "Starts combat logging when you enter an arena, so every match can be reviewed afterwards.",
        url: "https://www.curseforge.com/wow/addons/arenacoach",
        command: "",
        icon: "achievement_arena_2v2_7",
        flavors: ["retail"],
      },
      {
        name: "MiniWinLoss",
        label: "Win rates",
        summary: "Adds your wins, losses and win rate for each rated bracket to the conquest frame.",
        url: "https://www.curseforge.com/wow/addons/miniwinloss",
        command: "/miniwinloss",
        icon: "inv_bannerpvp_02",
        flavors: ["retail", "forever"],
      },
      {
        name: "Details! Damage Meter",
        label: "Damage and healing",
        summary: "Shows damage and healing by player and spell, so you can review where a fight was won or lost.",
        url: "https://www.curseforge.com/wow/addons/details",
        command: "/details options",
        icon: "ability_dualwield",
        flavors: ["classic"],
      },
    ],
  },
  {
    name: "Miscellaneous",
    addons: [
      {
        name: "Myslot",
        label: "Bar and keybind copy",
        summary: "Copies action bars, macros and keybinds between characters, so every alt plays with the same keys.",
        url: "https://www.curseforge.com/wow/addons/myslot",
        command: "/myslot",
        icon: "inv_misc_key_03",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "HonorLog",
        label: "Honor and rank planner",
        summary: "Logs your battlegrounds and honor and plans your next rank, so you know how many games it takes.",
        url: "https://www.curseforge.com/wow/addons/honorlog",
        command: "/honorlog config",
        icon: "inv_misc_coin_01",
        flavors: ["forever"],
      },
      {
        name: "Solo Shuffle Blocker",
        label: "Shuffle chat blocker",
        summary: "Ignores the other players in your Solo Shuffle and lifts it after a delay, which stops angry whispers.",
        url: "https://www.curseforge.com/wow/addons/solo-shuffle-blocker",
        command: "/ssb",
        icon: "inv_letter_15",
        flavors: ["retail"],
      },
      {
        name: "Leatrix Plus",
        label: "Many small options",
        summary: "Releases for you in PvP, blocks duel requests and adds class colors to the target and focus frames.",
        url: "https://www.curseforge.com/wow/addons/leatrix-plus",
        command: "/ltp",
        icon: "trade_engineering",
        flavors: ["retail", "classic", "forever"],
      },
      {
        name: "JustInTime",
        label: "Queue pop timer",
        summary: "Shows how long you have to accept a queue, and can hide Leave Queue so you never decline by mistake.",
        url: "https://www.curseforge.com/wow/addons/justintime",
        command: "/jit",
        icon: "inv_misc_pocketwatch_02",
        flavors: ["retail"],
      },
      {
        name: "Premade Groups Filter",
        label: "Group finder filter",
        summary: "Filters the group finder, for example to 3v3 groups whose leader is above the rating you set.",
        url: "https://www.curseforge.com/wow/addons/premade-groups-filter",
        command: "",
        icon: "inv_misc_groupneedmore",
        flavors: ["retail", "classic"],
      },
    ],
  },
];
