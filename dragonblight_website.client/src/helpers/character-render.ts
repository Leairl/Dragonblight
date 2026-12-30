import { getFlavor } from "./game-flavor";

const blizzardRenders = "https://render.worldofwarcraft.com/";

// A new picture replaces the old one at the same address, so the address changes every ten minutes: Cloudflare and the
// browser can't show an old one for longer
const pictureAge = 10 * 60 * 1000;

// The same picture from our own server as WebP, about a tenth of the size of Blizzard's PNG
export function smallRender(render: string): string {
  if (!render.startsWith(blizzardRenders) || !render.endsWith("-main-raw.png")) {
    return render;
  }
  return "/api/Render/" + render.slice(blizzardRenders.length, -".png".length) + ".webp?t=" + Math.floor(Date.now() / pictureAge);
}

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
