import { useEffect, useState } from "react";
import { Dragonblight } from "../../clients/Dragonblight";

type AskBadge = (client: Dragonblight.AltClient, server: string, characterName: string, region: string) => Promise<boolean>;

const askSupporter: AskBadge = (client, server, characterName, region) => client.isSupporter(server, characterName, region);
const askDeveloper: AskBadge = (client, server, characterName, region) => client.isDeveloper(server, characterName, region);

function useAccountBadge(ask: AskBadge, region: string | undefined, server: string | undefined, characterName: string | undefined): boolean {
  const key = `${region}/${server}/${characterName}`;
  // the character the answer was yes for, so it can't show on another one
  const [badgeKey, setBadgeKey] = useState<string>();

  useEffect(() => {
    if (region == null || server == null || characterName == null) {
      return;
    }
    let current = true;
    ask(new Dragonblight.AltClient(), server, characterName, region)
      .then((result) => {
        if (current && result) {
          setBadgeKey(key);
        }
      })
      .catch(() => undefined);
    return () => {
      current = false;
    };
  }, [ask, region, server, characterName, key]);

  return badgeKey === key;
}

// Whether the character is on a supporter's or a developer's account; false until the server says so, and never both.
// On Forever, which has no realms, the character's slug goes in the server's place too.
export function useIsSupporter(region: string | undefined, server: string | undefined, characterName: string | undefined): boolean {
  return useAccountBadge(askSupporter, region, server, characterName);
}

export function useIsDeveloper(region: string | undefined, server: string | undefined, characterName: string | undefined): boolean {
  return useAccountBadge(askDeveloper, region, server, characterName);
}
