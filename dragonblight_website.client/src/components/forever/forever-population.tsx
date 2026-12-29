import React from "react";
import { Popover, Skeleton } from "@radix-ui/themes";
import { RegionFlag } from "../ladder-controls/ladder-controls";
import { formatCount, formatShare } from "../class-leaderboard-analytics/stats-format";
import "./forever-population.css";

export interface PopulationGroup {
  region: string;
  rulesetId: number;
  faction: string;
  count: number;
}

interface ForeverPopulationProps {
  groups: PopulationGroup[];
  rulesets: { id: number; name: string }[];
  //"all" or a ruleset id
  ruleset: string;
  region: string;
  onRuleset: (ruleset: string) => void;
  onRegion: (region: "us" | "eu") => void;
  loading: boolean;
  //guilds and when it was counted, or what is wrong
  facts: string[];
}

function sum(groups: PopulationGroup[]): number {
  return groups.reduce((total, g) => total + g.count, 0);
}

//How many characters were counted, and the page's ruleset and region choice. Everything that can be picked is a tab, and
//a tab's number is what picking it shows: rulesets count the picked region, regions the picked ruleset.
const ForeverPopulation: React.FC<ForeverPopulationProps> = (props) => {
  const inRegion = props.groups.filter((g) => g.region === props.region);
  const inRuleset = props.groups.filter((g) => props.ruleset === "all" || String(g.rulesetId) === props.ruleset);
  const shown = inRuleset.filter((g) => g.region === props.region);

  function factionCount(faction: string) {
    return sum(shown.filter((g) => g.faction === faction.toUpperCase()));
  }

  function count(value: number, all: number, showShare: boolean) {
    return (
      <span className="population-count">
        {props.loading && <Skeleton width="84px" height="16px" className="my-1" />}
        {!props.loading && value === 0 && <b>–</b>}
        {!props.loading && value > 0 && <b>{formatCount(value)}</b>}
        {!props.loading && value > 0 && showShare && formatShare(value, all)}
      </span>
    );
  }

  function rulesetTile(id: string, name: React.ReactNode, value: number) {
    return (
      <button key={id} type="button" className="population-option" disabled={props.loading} aria-pressed={props.ruleset === id} onClick={() => props.onRuleset(id)}>
        <span className="population-name">{name}</span>
        {count(value, sum(inRegion), id !== "all")}
      </button>
    );
  }

  return (
    <section className="population-card" aria-labelledby="population-title" aria-busy={props.loading}>
      <div>
        <h2 id="population-title">Player population</h2>
        <div className="population-total">
          {props.loading && <Skeleton width="150px" height="28px" className="my-1.5" />}
          {!props.loading && <><b>{formatCount(sum(props.groups))}</b>characters</>}
        </div>
        <div className="population-facts">
          {props.facts.map((fact) => <span key={fact}>{fact}</span>)}
          <Popover.Root>
            <Popover.Trigger>
              <button type="button">How this is counted</button>
            </Popover.Trigger>
            <Popover.Content size="2" maxWidth="min(420px, var(--radix-popover-content-available-width))">
              <div className="flex flex-col gap-2 text-sm">
                <p>
                  Blizzard doesn't publish Forever population figures. Each character searched on Dragonblight brings in
                  their guild, and every member level 10 or higher is counted under the guild's ruleset.
                </p>
                <p>
                  A character's spec is the talent tree they have the most points in. Specs are filled in a few minutes
                  after a guild is counted.
                </p>
                <p>The sample is refreshed every hour. Characters not seen in 30 days drop out.</p>
              </div>
            </Popover.Content>
          </Popover.Root>
        </div>
      </div>
      <div className="population-factions">
        {["Alliance", "Horde"].map((faction) => (
          <div key={faction}>
            <span className="population-name"><img src={`/Factions/${faction}.png`} alt="" width={18} height={18} />{faction}</span>
            {count(factionCount(faction), sum(shown), true)}
          </div>
        ))}
        <div className="population-split" aria-hidden="true">
          {!props.loading && ["Alliance", "Horde"].map((faction) => <i key={faction} style={{ flex: `${factionCount(faction)} 0 0` }} />)}
        </div>
      </div>
      <div className="population-options">
        <div className="population-rulesets" role="group" aria-label="Ruleset">
          {rulesetTile("all", <>All <span className="population-all">rulesets</span></>, sum(inRegion))}
          {props.rulesets.map((ruleset) =>
            rulesetTile(String(ruleset.id), ruleset.name, sum(inRegion.filter((g) => g.rulesetId === ruleset.id))))}
        </div>
        <div className="population-regions" role="group" aria-label="Region">
          {(["us", "eu"] as const).map((region) => (
            <button key={region} type="button" className="population-option" disabled={props.loading} aria-pressed={props.region === region} onClick={() => props.onRegion(region)}>
              <span className="population-name"><RegionFlag region={region} />{region.toUpperCase()}</span>
              {count(sum(inRuleset.filter((g) => g.region === region)), sum(inRuleset), true)}
            </button>
          ))}
        </div>
      </div>
    </section>
  );
};

export default ForeverPopulation;
