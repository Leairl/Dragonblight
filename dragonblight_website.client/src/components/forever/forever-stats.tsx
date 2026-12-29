import { useEffect, useState } from "react";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { raceIcon, specDisplayName, specIcon } from "../../helpers/forever-names";
import ClassBar from "../class-leaderboard-analytics/class-bar";
import { formatPlayers } from "../class-leaderboard-analytics/stats-format";
import StatsTable, { StatsTableRow } from "../class-leaderboard-analytics/stats-table";
import ForeverPopulation from "./forever-population";
import "../ladder-controls/ladder-page.css";
import "../class-leaderboard-analytics/class-leaderboard-analytic.css";

interface Ruleset {
  id: number;
  name: string;
}

// Forever's rulesets, which take the place of realms. The ids are Blizzard's (from
// /data/wow/ruleset/index); US and EU use the same four.
const rulesets: Ruleset[] = [
  { id: 1, name: "PvP" },
  { id: 2, name: "Normal" },
  { id: 3, name: "Roleplay" },
  { id: 15, name: "Roleplay PvP" },
];

// Totals each key's counts across the groups, highest first.
function countBy(groups: Dragonblight.ForeverStatsGroup[], key: (g: Dragonblight.ForeverStatsGroup) => string): [string, number][] {
  const counts = new Map<string, number>();
  for (const g of groups) {
    const k = key(g);
    counts.set(k, (counts.get(k) ?? 0) + g.count);
  }
  return [...counts.entries()].sort((a, b) => b[1] - a[1]);
}

// "13 min ago", for when the sample was last counted
function timeAgo(when: Date, now: number): string {
  const minutes = Math.floor((now - when.getTime()) / 60000);
  if (minutes < 1) {
    return "just now";
  }
  if (minutes < 60) {
    return `${minutes} min ago`;
  }
  const hours = Math.floor(minutes / 60);
  if (hours < 24) {
    return `${hours} hr ago`;
  }
  return when.toLocaleDateString();
}

// WoW: Forever's stats: the population card, then the class bar and the spec and race tables the
// retail and classic Stats page has. Blizzard publishes no population figures,
// so everything here is counted from a sample that ForeverStatsJob builds on the server: the
// guilds of characters searched on Dragonblight, and everyone level 10+ in them.
// Route: /forever/stats
function ForeverStats() {
  const [summary, setSummary] = useState<Dragonblight.ForeverStatsSummary>();
  const [failed, setFailed] = useState(false);
  const [region, setRegion] = useState("us");
  // "all" or a ruleset id
  const [rulesetFilter, setRulesetFilter] = useState("all");
  const [selectedClass, setSelectedClass] = useState<string | null>(null);
  const [selectedSpec, setSelectedSpec] = useState<string | null>(null);

  useEffect(() => {
    new Dragonblight.ForeverStatsClient()
      .getStats()
      .then(setSummary)
      .catch((error) => {
        console.error(error);
        setFailed(true);
      });
  }, []);

  const loading = summary === undefined && !failed;

  // keeps "Updated N min ago" current while the page stays open
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 60000);
    return () => window.clearInterval(timer);
  }, []);
  // spec names as players know them, so the cards, filters and icons all use the same one
  const allGroups = (summary?.groups ?? []).map((g) => ({ ...g, specName: specDisplayName(g.specName) }));

  // ---- the class, spec and race cards: the chosen region and ruleset ----
  const shownGroups = allGroups.filter(
    (g) => g.region === region && (rulesetFilter === "all" || String(g.rulesetId) === rulesetFilter)
  );
  const totalCharacters = shownGroups.reduce((total, g) => total + g.count, 0);

  function ClassClick(className: string) {
    setSelectedSpec(null);
    if (selectedClass === className) {
      setSelectedClass(null);
    } else {
      setSelectedClass(className);
    }
  }

  function SpecClick(specFullName: string) {
    if (selectedSpec === specFullName) {
      setSelectedSpec(null);
    } else {
      setSelectedSpec(specFullName);
    }
  }

  //another ruleset or region starts with nothing picked
  function RulesetClick(ruleset: string) {
    setRulesetFilter(ruleset);
    setSelectedClass(null);
    setSelectedSpec(null);
  }

  function RegionClick(regionName: string) {
    setRegion(regionName);
    setSelectedClass(null);
    setSelectedSpec(null);
  }

  const classes = countBy(shownGroups, (g) => g.className).map(([className, count]) => ({ className, count }));

  // characters who haven't spent a talent point have no spec, so they sit out of this card only
  const specCounts = countBy(shownGroups.filter((g) => g.specName !== ""), (g) => `${g.specName}|${g.className}`);
  const specTotal = specCounts.reduce((total, [, count]) => total + count, 0);
  const specRows: StatsTableRow[] = specCounts
    .map(([key, count], index) => {
      const [specName, className] = key.split("|");
      const specFullName = `${specName} ${className}`;
      return {
        key: specFullName,
        className,
        name: <><img src={specIcon(specName, className)} alt="" /><span title={specFullName}>{specFullName}</span></>,
        count,
        rank: index + 1,
        barColor: ClassColor.get(className),
        selected: selectedSpec === specFullName,
        dimmed: selectedSpec !== null && selectedSpec !== specFullName,
        onClick: () => SpecClick(specFullName),
      };
    })
    .filter((row) => selectedClass === null || row.className === selectedClass);
  const shownSpecCharacters = specRows.reduce((total, row) => total + row.count, 0);

  let specTitle = "All Specs";
  if (selectedClass !== null) {
    specTitle = selectedClass + " Specs";
  }

  //the race card follows the selected spec, then the selected class, and otherwise shows everyone
  let raceTitle = "All Races";
  let raceGroups = shownGroups;
  if (selectedSpec !== null) {
    raceTitle = selectedSpec + " Races";
    raceGroups = shownGroups.filter((g) => `${g.specName} ${g.className}` === selectedSpec);
  } else if (selectedClass !== null) {
    raceTitle = selectedClass + " Races";
    raceGroups = shownGroups.filter((g) => g.className === selectedClass);
  }
  const raceRows: StatsTableRow[] = countBy(raceGroups, (g) => g.raceName).map(([raceName, count], index) => ({
    key: raceName,
    name: <><img src={raceIcon(raceName)} alt="" /><span title={raceName}>{raceName}</span></>,
    count,
    rank: index + 1,
  }));
  const totalRaceCharacters = raceRows.reduce((total, r) => total + r.count, 0);

  // the server sends a null updatedAt until the first count finishes
  const facts: string[] = [];
  if (failed) {
    facts.push("Unavailable");
  } else if (summary !== undefined && !summary.updatedAt) {
    facts.push("First count running");
  } else if (summary !== undefined && summary.updatedAt) {
    facts.push(`${summary.guilds.toLocaleString()} guilds`);
    facts.push("Updated " + timeAgo(new Date(summary.updatedAt), now));
  }

  return (
    <div className="ladder-page stats-page forever-stats-page">
      <ForeverPopulation
        groups={allGroups}
        rulesets={rulesets}
        ruleset={rulesetFilter}
        region={region}
        onRuleset={RulesetClick}
        onRegion={RegionClick}
        loading={loading}
        facts={facts}
      />
      <ClassBar
        classes={classes}
        total={totalCharacters}
        selectedClass={selectedClass}
        onSelect={ClassClick}
        loading={loading}
        skeletonClasses={9}
      />
      <div className="stats-columns">
        <StatsTable
          className="stats-specs"
          title={specTitle}
          note={formatPlayers(shownSpecCharacters)}
          nameHeader="Spec"
          countHeader="Players"
          rows={specRows}
          total={specTotal}
          max={specCounts[0]?.[1] ?? 1}
          loading={loading}
          skeletonRows={27}
          emptyText="No characters"
        />
        <StatsTable
          className="stats-races"
          title={raceTitle}
          note={formatPlayers(totalRaceCharacters)}
          nameHeader="Race"
          countHeader="Players"
          rows={raceRows}
          total={totalRaceCharacters}
          max={raceRows[0]?.count ?? 1}
          loading={loading}
          skeletonRows={10}
          emptyText="No characters"
        />
      </div>
    </div>
  );
}

export default ForeverStats;
