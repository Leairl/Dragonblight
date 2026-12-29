import { useEffect, useState } from "react";
import { Dragonblight } from "../../clients/Dragonblight";

// Whether the character is on a supporter's account; false until the server says so. On Forever, which has no
// realms, the character's slug goes in the server's place too.
export function useIsSupporter(region: string | undefined, server: string | undefined, characterName: string | undefined): boolean {
  const key = `${region}/${server}/${characterName}`;
  // the character the answer was yes for, so it can't show on another one
  const [supporterKey, setSupporterKey] = useState<string>();

  useEffect(() => {
    if (region == null || server == null || characterName == null) {
      return;
    }
    let current = true;
    new Dragonblight.AltClient()
      .isSupporter(server, characterName, region)
      .then((result) => {
        if (current && result) {
          setSupporterKey(key);
        }
      })
      .catch(() => undefined);
    return () => {
      current = false;
    };
  }, [region, server, characterName, key]);

  return supporterKey === key;
}
