export interface ClassPlatform {
  src: string;
  /** where the middle of the standing surface is, as a fraction of the artwork's height from its top */
  surface: number;
  /** size against the default platform width */
  scale: number;
  /** where its base starts to rise out of the snow, from the artwork's bottom edge. Default 6% */
  base?: string;
}

function platform(file: string, surface: number, scale: number): ClassPlatform {
  return { src: `/ClassPlatforms/${file}.webp`, surface, scale };
}

const classPlatforms: Record<string, ClassPlatform> = {
  "Death Knight": platform("deathknight", 0.495, 0.85),
  "Demon Hunter": { ...platform("demonhunter", 0.51, 1), base: "20%" },
  "Druid": platform("druid", 0.53, 1),
  "Evoker": platform("evoker", 0.515, 0.9),
  "Hunter": platform("hunter", 0.49, 0.96),
  "Mage": platform("mage", 0.53, 0.88),
  "Monk": platform("monk", 0.47, 0.95),
  "Paladin": platform("paladin", 0.57, 0.92),
  "Priest": platform("priest", 0.6, 1),
  "Rogue": platform("rogue", 0.52, 0.94),
  "Shaman": platform("shaman", 0.54, 0.89),
  "Warlock": platform("warlock", 0.63, 1.1),
  "Warrior": platform("warrior", 0.52, 1),
};

export function classPlatform(className: string | undefined): ClassPlatform | undefined {
  return classPlatforms[className ?? ""];
}
