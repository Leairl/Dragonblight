import { getFlavor } from "./game-flavor";

// Blizzard keeps a character's last picture at an address made of their id, also while their profile is hidden.
// Forever has no realms, so its addresses have none either.
export function characterRender(region: string, realmSlug: string | undefined, id: number | undefined): string | undefined {
  if (!region || !id) {
    return undefined;
  }
  const flavor = getFlavor();
  let place = region.toLowerCase();
  if (flavor !== "retail") {
    place = `${flavor}-${place}`;
  }
  let folder = "character";
  if (flavor !== "forever") {
    if (!realmSlug) {
      return undefined;
    }
    folder = `character/${realmSlug}`;
  }
  return `https://render.worldofwarcraft.com/${place}/${folder}/${id % 256}/${id}-main-raw.png`;
}
