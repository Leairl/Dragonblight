//What a spec does in a team, for the Stats page. Every spec left out of these lists is melee.
//Keyed by spec and class, since names like Holy, Frost and Protection belong to more than one class.
//The same lists work for retail and MoP Classic: a spec one of them lacks just never comes up.
export type SpecRole = "Tank" | "Healer" | "Ranged" | "Melee";

const tanks = [
  "Protection Warrior",
  "Protection Paladin",
  "Blood Death Knight",
  "Vengeance Demon Hunter",
  "Guardian Druid",
  "Brewmaster Monk",
];

const healers = [
  "Holy Paladin",
  "Holy Priest",
  "Discipline Priest",
  "Restoration Shaman",
  "Restoration Druid",
  "Mistweaver Monk",
  "Preservation Evoker",
];

const ranged = [
  "Beast Mastery Hunter",
  "Marksmanship Hunter",
  "Shadow Priest",
  "Elemental Shaman",
  "Arcane Mage",
  "Fire Mage",
  "Frost Mage",
  "Affliction Warlock",
  "Demonology Warlock",
  "Destruction Warlock",
  "Balance Druid",
  "Devastation Evoker",
  "Augmentation Evoker",
  "Devourer Demon Hunter",
];

//Survival fights at range in MoP Classic and in melee on retail
export function specRole(className: string, specName: string, isClassic: boolean): SpecRole {
  const name = specName + " " + className;
  if (tanks.includes(name)) {
    return "Tank";
  }
  if (healers.includes(name)) {
    return "Healer";
  }
  if (ranged.includes(name) || (isClassic && name === "Survival Hunter")) {
    return "Ranged";
  }
  return "Melee";
}
