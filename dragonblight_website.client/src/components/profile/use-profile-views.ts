import { useEffect, useState } from "react";
import { Dragonblight } from "../../clients/Dragonblight";
import { getFlavor } from "../../helpers/game-flavor";

const client = new Dragonblight.ProfileViewClient();

//visits still being counted: React runs effects twice in development, and both share one request
const counting = new Map<string, Promise<number>>();

function countView(region: string, characterName: string, server: string | undefined): Promise<number> {
  const key = [getFlavor(), region, server ?? "", characterName].join("/");
  let request = counting.get(key);
  if (!request) {
    request = client.view(region, characterName, server).finally(() => counting.delete(key));
    counting.set(key, request);
  }
  return request;
}

/** Counts this visit to a character's profile, and returns how many there are. Undefined until that's known. */
export function useProfileViews(region: string | undefined, characterName: string | undefined, server?: string): number | undefined {
  const profile = `${region}/${server}/${characterName}`;
  const [result, setResult] = useState<{ profile: string; views: number } | undefined>(undefined);

  useEffect(() => {
    if (!region || !characterName) {
      return;
    }
    let ignore = false;
    countView(region, characterName, server)
      .then((views) => {
        if (!ignore) {
          setResult({ profile, views });
        }
      })
      //the profile is fine without its count
      .catch(() => undefined);
    return () => {
      ignore = true;
    };
  }, [profile, region, characterName, server]);

  if (result?.profile !== profile) {
    return undefined;
  }
  return result.views;
}
