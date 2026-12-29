import type { CSSProperties } from "react";
import { useParams } from "react-router";
import { Button, Flex, Heading, Skeleton, Text } from "@radix-ui/themes";
import { Dragonblight } from "../../../clients/Dragonblight";
import { useForeverTab } from "../forever-data";
import { pvpRankIcon, pvpRankName, topPvpRank } from "./pvp-rank";
import "./forever-pvp.css";

const allRanks = Array.from({ length: topPvpRank }, (_, i) => i + 1);

interface Record {
  won: number;
  lost: number;
  //share of the decided games, null before the first one
  winPercent: number | null;
}

function toRecord(won: number, lost: number): Record {
  const games = won + lost;
  if (games === 0) {
    return { won, lost, winPercent: null };
  }
  return { won, lost, winPercent: (won / games) * 100 };
}

function percentText(record: Record): string {
  if (record.winPercent === null) {
    return "—";
  }
  return record.winPercent.toFixed(1) + "%";
}

//Every rank badge in order: the ones reached in color, the rest dimmed
function RankTrack({ rank, faction }: { rank: number; faction: string | undefined }) {
  if (pvpRankIcon(1, faction) === undefined) {
    return null;
  }

  function rankClass(step: number): string {
    if (step === rank) {
      return "forever-pvp-rank reached current";
    }
    if (step < rank) {
      return "forever-pvp-rank reached";
    }
    return "forever-pvp-rank";
  }

  return (
    <ol className="forever-pvp-ranks" aria-label={`Rank ${rank} of ${topPvpRank}`}>
      {allRanks.map((step) => (
        <li key={step} className={rankClass(step)} title={pvpRankName(step, faction)}>
          <img src={pvpRankIcon(step, faction)} width={44} height={44} alt={pvpRankName(step, faction)} />
          <span aria-hidden="true">{step}</span>
        </li>
      ))}
    </ol>
  );
}

function RecordRow({ name, record, total }: { name: string; record: Record; total?: boolean }) {
  let className = "forever-pvp-row";
  if (total) {
    className += " total";
  }
  return (
    <tr className={className}>
      <th scope="row">{name}</th>
      <td className="forever-pvp-number">{record.won.toLocaleString()}</td>
      <td className="forever-pvp-number">{record.lost.toLocaleString()}</td>
      <td className="forever-pvp-percent">{percentText(record)}</td>
      <td className="forever-pvp-bar" aria-hidden="true">
        {record.winPercent !== null && <i style={{ "--win": record.winPercent / 100 } as CSSProperties} />}
      </td>
    </tr>
  );
}

//Most played first, with all of them added up at the end
function Battlegrounds({ maps }: { maps: Dragonblight.PvpMapStatistic[] }) {
  const rows = maps
    .map((map, index) => ({
      key: map.world_map?.id ?? `map-${index}`,
      name: map.world_map?.name ?? "Unknown battleground",
      record: toRecord(map.match_statistics?.won ?? 0, map.match_statistics?.lost ?? 0),
    }))
    .sort((a, b) => b.record.won + b.record.lost - (a.record.won + a.record.lost));
  const all = toRecord(
    rows.reduce((sum, row) => sum + row.record.won, 0),
    rows.reduce((sum, row) => sum + row.record.lost, 0),
  );

  return (
    <table className="forever-pvp-table">
      <thead>
        <tr>
          <th scope="col">Battleground</th>
          <th scope="col" className="forever-pvp-number">Won</th>
          <th scope="col" className="forever-pvp-number">Lost</th>
          <th scope="col" className="forever-pvp-percent">Win rate</th>
          <th className="forever-pvp-bar" aria-hidden="true"></th>
        </tr>
      </thead>
      <tbody>
        {rows.map((row) => <RecordRow key={row.key} name={row.name} record={row.record} />)}
        {rows.length > 1 && <RecordRow name="All" record={all} total />}
      </tbody>
    </table>
  );
}

function ForeverPvp({ faction }: { faction?: string }) {
  const { region, characterSlug } = useParams();
  const [state, retry] = useForeverTab("pvp", region, characterSlug, {
    missing: "PvP data is not available for this character.",
    failed: "Unable to load PvP data. Please try again.",
  });

  if (!region || !characterSlug) return <p>Select a character to view PvP data.</p>;

  let data: Dragonblight.ForeverPvpSummary | undefined;
  if (state.status === "loaded") {
    data = state.data;
  }
  const maps = data?.pvp_map_statistics ?? [];
  const rank = data?.pvp_rank ?? undefined;

  return (
    <section className="forever-pvp-pane" aria-label="Character PvP summary" aria-busy={state.status === "loading"}>
      <Heading size="4" mb="4">PvP summary</Heading>
      {state.status === "loading" && (
        <div role="status">
          <span className="sr-only">Loading PvP data</span>
          <Skeleton height="178px" />
          <Skeleton height="200px" mt="3" />
        </div>
      )}
      {state.status === "error" && (
        <Flex direction="column" align="start" gap="3" role="alert">
          <Text as="p" size="2">{state.message}</Text>
          <Button variant="soft" color="gray" size="1" onClick={retry}>Retry</Button>
        </Flex>
      )}
      {data && (
        <>
          <div className="forever-pvp-card">
            <div className="forever-pvp-top">
              <div>
                <h3 className="forever-pvp-title">{pvpRankName(rank, faction)}</h3>
                {rank !== undefined && <p className="forever-pvp-label">Rank {rank} of {topPvpRank}</p>}
              </div>
              <div className="forever-pvp-kills">
                <b>{data.honorable_kills?.toLocaleString() ?? "—"}</b>
                <p className="forever-pvp-label">Honorable kills</p>
              </div>
            </div>
            {rank !== undefined && <RankTrack rank={rank} faction={faction} />}
          </div>
          <div className="forever-pvp-card">
            {maps.length === 0 && <p className="forever-pvp-empty">No battlegrounds played</p>}
            {maps.length > 0 && <Battlegrounds maps={maps} />}
          </div>
        </>
      )}
    </section>
  );
}

export default ForeverPvp;
