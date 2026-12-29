import { Skeleton } from "@radix-ui/themes";
import type { AltsState } from "./use-alts";

// A cell whose value the server hasn't got yet, or couldn't get.
function AltPending({ state }: { state: AltsState }) {
  if (state === "filling") {
    return <Skeleton className="alt-pending" />;
  }
  return <span className="alt-none">?</span>;
}

export default AltPending;
