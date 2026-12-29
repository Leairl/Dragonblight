import { KeyboardEvent, useEffect, useMemo, useRef } from "react";
import debounce from "lodash/debounce";

//how long after the last letter a search starts
const searchDelayMs = 150;

//For the search boxes: runs the search shortly after the last letter. "isNewest" is false once something else was typed,
//so a slow answer can't replace newer results. The last results stay on screen until then, but the keys don't pick from them.
export function useTypedSearch(search: (term: string, isNewest: () => boolean) => Promise<void>) {
  const typed = useRef({ count: 0, pending: false });
  const latestSearch = useRef(search);
  useEffect(() => {
    latestSearch.current = search;
  });

  const delayedSearch = useMemo(
    () =>
      debounce(async (run: () => Promise<void>) => {
        await run();
      }, searchDelayMs),
    []
  );
  useEffect(() => () => delayedSearch.cancel(), [delayedSearch]);

  function onChange(text: string) {
    typed.current.count += 1;
    typed.current.pending = true;
    const count = typed.current.count;
    const isNewest = () => typed.current.count === count;
    delayedSearch(async () => {
      await latestSearch.current(text.trim(), isNewest);
      if (isNewest()) {
        typed.current.pending = false;
      }
    });
  }

  function onKeyDownCapture(event: KeyboardEvent) {
    if (typed.current.pending && ["Enter", "ArrowUp", "ArrowDown"].includes(event.key)) {
      event.preventDefault();
      event.stopPropagation();
    }
  }

  return { onChange, onKeyDownCapture };
}
