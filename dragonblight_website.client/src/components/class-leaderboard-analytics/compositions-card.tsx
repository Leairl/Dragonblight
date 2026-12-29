import React, { useEffect, useState } from "react";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { specIcon } from "../../helpers/classIconHelper";
import { specsForFlavor } from "../../helpers/composition-score";
import { getFlavor } from "../../helpers/game-flavor";
import StatsTable, { StatsTableRow } from "./stats-table";

const shownCompositions = 25;

//Healers always go last. In 2v2 the damage specs share one group, and in bigger teams casters and other
//ranged specs go before melee. Tanks and anything unknown sit with melee.
function roleOrder(spec: Dragonblight.CompositionSpec, teamSize: number): number {
  const profile = specsForFlavor(getFlavor()).find((s) => s.className === spec.className && s.specName === spec.specName);
  if (profile?.role === "Healer") {
    return 2;
  }
  if (profile?.role === "Ranged DPS" && teamSize > 2) {
    return 1;
  }
  return 0; 
}

//Compared by character code rather than locale, so specs in the same role read in ASCII order
function compareAscii(a: string, b: string): number {
  if (a < b) {
    return -1;
  }
  if (a > b) {
    return 1;
  }
  return 0;
}

function sortSpecs(specs: Dragonblight.CompositionSpec[]): Dragonblight.CompositionSpec[] {
  return [...specs].sort((a, b) =>
    roleOrder(a, specs.length) - roleOrder(b, specs.length) || compareAscii(a.specName, b.specName) || compareAscii(a.className, b.className));
}

interface CompositionsCardProps {
  region: string;
  bracket: string;
  bracketLabel: string;
  rating: number;
}

//The team compositions played by the most different teams at a rating over the last week. Teams are worked
//out from players gaining the same record between ladder syncs, so these are estimates rather than Blizzard's data.
const CompositionsCard: React.FC<CompositionsCardProps> = (props) => {
  const [compositions, setCompositions] = useState<Dragonblight.CompositionCounts[]>([]);
  const [loading, setLoading] = useState<boolean>(true);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    new Dragonblight.LeaderboardAnalyticsClient()
      .getCompositions(props.region, props.bracket)
      .then((result) => {
        if (!cancelled) {
          setCompositions(result ?? []);
        }
      })
      .catch(() => {
        if (!cancelled) {
          setCompositions([]);
        }
      })
      .finally(() => {
        if (!cancelled) {
          setLoading(false);
        }
      });
    return () => {
      cancelled = true;
    };
  }, [props.region, props.bracket]);

  const counted = compositions
    .map((composition) => ({ specs: sortSpecs(composition.specs), count: composition.countsAtRating[props.rating] ?? 0 }))
    .filter((row) => row.count > 0)
    .sort((a, b) => b.count - a.count);
  const total = counted.reduce((sum, row) => sum + row.count, 0);

  const rows: StatsTableRow[] = counted.slice(0, shownCompositions).map((row, index) => ({
    key: row.specs.map((s) => s.specName + s.className).join(),
    rank: index + 1,
    count: row.count,
    name: row.specs.map((spec, specIndex) => (
      <span
        key={specIndex}
        className="stats-comp-spec"
        title={`${spec.specName} ${spec.className}`}
        style={{ "--class-color": ClassColor.get(spec.className) } as React.CSSProperties}
      >
        <img src={specIcon(spec.className, spec.specName)} alt="" />
        {spec.specName}
      </span>
    )),
  }));

  return (
    <StatsTable
      className="stats-comps"
      title={props.bracketLabel + " Compositions"}
      note="Estimated, last 7 days"
      nameHeader="Composition"
      countHeader="Teams"
      rows={rows}
      total={total}
      max={counted[0]?.count ?? 1}
      loading={loading}
      skeletonRows={shownCompositions}
      emptyText="No compositions"
    />
  );
};

export default CompositionsCard;
