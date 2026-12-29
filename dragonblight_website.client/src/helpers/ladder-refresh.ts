import { useEffect, useState } from "react";
import { getFlavor } from "./game-flavor";

const channelName = "character-refreshed";

//the server moves the character on its ladders after it has answered the refresh, so a page looks more than once
const lookAgainAfter = [3000, 10000, 25000];

interface CharacterRefreshed {
  region: string;
  flavor: string;
  at: number;
}

//the profile reloads itself after a refresh. What it announced is kept with the page's place in the browser's
//history, so that opening the rankings in the same tab right after knows of it too
const fromBeforeReload: CharacterRefreshed | undefined = window.history.state?.characterRefreshed;

//tells the rankings and activity pages that a character was just updated. For right before the page reloads
export function announceCharacterRefresh(region: string) {
  const channel = new BroadcastChannel(channelName);
  const message: CharacterRefreshed = { region: region.toLowerCase(), flavor: getFlavor(), at: Date.now() };
  channel.postMessage(message);
  channel.close();
  window.history.replaceState({ ...window.history.state, characterRefreshed: message }, "");
}

//goes up each time a ladder page of this region should fetch its rows again
export function useCharacterRefreshes(region: string): number {
  const [refreshes, setRefreshes] = useState<number>(0);
  useEffect(() => {
    const timers: ReturnType<typeof setTimeout>[] = [];
    const channel = new BroadcastChannel(channelName);
    function lookAgain(refreshed: CharacterRefreshed) {
      if (refreshed.region !== region.toLowerCase() || refreshed.flavor !== getFlavor()) {
        return;
      }
      for (const delay of lookAgainAfter) {
        const wait = refreshed.at + delay - Date.now();
        if (wait > 0) {
          timers.push(setTimeout(() => setRefreshes((count) => count + 1), wait));
        }
      }
    }
    channel.onmessage = (event: MessageEvent<CharacterRefreshed>) => lookAgain(event.data);
    if (fromBeforeReload) {
      lookAgain(fromBeforeReload);
    }
    return () => {
      channel.close();
      timers.forEach(clearTimeout);
    };
  }, [region]);
  return refreshes;
}
