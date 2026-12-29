export interface ClassPlatform {
  src: string;
  /** where the middle of the standing surface is, as a fraction of the artwork's height from its top */
  surface: number;
  /** size against the default platform width */
  scale: number;
  /** where its base starts to rise out of the snow, from the artwork's bottom edge. Default 6% */
  base?: string;
  /** how much of its height it takes to come all the way out of the snow. Default 34% */
  rise?: string;
}

function platform(file: string, surface: number, scale: number): ClassPlatform {
  return { src: `/ClassPlatforms/${file}.webp`, surface, scale };
}

// artwork that comes with its own snow around the base, so only its very edge has to melt into the scene
function snowy(file: string, surface: number, scale: number): ClassPlatform {
  return { ...platform(file, surface, scale), base: "1%", rise: "14%" };
}

const classPlatforms: Record<string, ClassPlatform> = {
  "Death Knight": platform("deathknight", 0.495, 0.85),
  "Demon Hunter": snowy("demonhunter", 0.555, 1.1),
  "Druid": snowy("druid", 0.559, 1.1),
  "Evoker": snowy("evoker", 0.494, 1.15),
  "Hunter": platform("hunter", 0.49, 0.96),
  "Mage": platform("mage", 0.53, 0.88),
  "Monk": snowy("monk", 0.536, 1.15),
  "Paladin": snowy("paladin", 0.540, 1.1),
  "Priest": snowy("priest", 0.585, 1.1),
  "Rogue": snowy("rogue", 0.500, 1.2),
  "Shaman": snowy("shaman", 0.536, 1.25),
  "Warlock": snowy("warlock", 0.588, 1.1),
  "Warrior": snowy("warrior", 0.575, 1.1),
};

export function classPlatform(className: string | undefined): ClassPlatform | undefined {
  return classPlatforms[className ?? ""];
}
