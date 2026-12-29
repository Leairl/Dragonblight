import React, { useEffect, useRef, useState } from 'react';
import { SegmentedControl, Slider } from "@radix-ui/themes";
import "../ladder-controls/ladder-page.css";
import "./class-leaderboard-analytic.css"
import { Dragonblight } from "../../clients/Dragonblight";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { ClassColor } from '../../helpers/classColorHelper';
import { RegionToggle } from "../ladder-controls/ladder-controls";
import { specIcon } from "../../helpers/classIconHelper";
import { specRole } from "../../helpers/spec-role";
import { brackets, getFlavor } from "../../helpers/game-flavor";
import { bracketLabels, bracketSlug } from "../../helpers/solo-bracket-specs";
import CompositionsCard from "./compositions-card";
import ClassBar from "./class-bar";
import { formatPlayers } from "./stats-format";
import StatsTable, { StatsTableRow } from "./stats-table";

//these need to match SpecStatRatings on the server, which only counts these ratings
const minRating = 1500;
const maxRating = 2700;
const ratingStep = 100;

//only these brackets have teams to find. Shuffle and Blitz are solo queues, and Rated Battleground teams are too big
const compositionBrackets = ["2v2", "3v3", "5v5"];

const ClassAnalytics: React.FC = () => {
  const { URLregion, URLbracket } = useParams();
  const navigate = useNavigate();
  //lives in the url, so a link opens on the page it was shared from
  const [params, setParams] = useSearchParams();
  const showCompositions = params.get("view") === "compositions";
  const [loading, setLoading] = useState<boolean>(true);
  const [region, setRegion] = useState<string>(URLregion ?? "us");
  const [bracket, setBracket] = useState<string>(URLbracket ?? "3v3");
  const [rating, setRating] = useState<number>(1500);
  const [specStats, setSpecStats] = useState<Dragonblight.SpecRatingCounts[]>([]);
  const [selectedClass, setSelectedClass] = useState<string | null>(null);
  const [selectedSpec, setSelectedSpec] = useState<string | null>(null);

  const ratingRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    new Dragonblight.LeaderboardAnalyticsClient()
      .getSpecStatistics(region, bracket)
      .then((result) => {
        if (!cancelled) {
          setSpecStats(result ?? []);
        }
      })
      .catch((error) => {
        console.error(error);
        if (!cancelled) {
          setSpecStats([]);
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
  }, [region, bracket]);

  //Radix puts a label given to the slider on its wrapper, where a screen reader on the handle misses it
  useEffect(() => {
    ratingRef.current?.querySelector("[role=slider]")?.setAttribute("aria-label", "Min rating");
  }, []);

  function viewQuery(): string {
    if (showCompositions) {
      return "?view=compositions";
    }
    return "";
  }

  //the bracket on screen might have no compositions, so that page opens on 3v3 instead
  function ViewClick(view: string) {
    if (view === "compositions") {
      let nextBracket = bracket;
      if (!compositionBrackets.includes(bracket)) {
        nextBracket = "3v3";
        setBracket(nextBracket);
      }
      navigate(`/class-stats/${region}/${nextBracket}?view=compositions`, { replace: true });
    } else {
      setParams({}, { replace: true });
    }
  }

  function BracketClick(bracketName: string) {
    if (bracket !== bracketName) {
      navigate(`/class-stats/${region}/${bracketName}${viewQuery()}`, { replace: true });
      setBracket(bracketName);
    }
  }

  function RegionClick(regionName: string) {
    if (region !== regionName) {
      navigate(`/class-stats/${regionName}/${bracket}${viewQuery()}`, { replace: true });
      setRegion(regionName);
    }
  }

  //clicking the selected class or spec again clears it. A selected spec may not be in the new class, so it clears too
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

  const specCounts = new Map<string, { className: string; specName: string; count: number }>();
  for (const stat of specStats) {
    const count = stat.playersAtRating[rating] ?? 0;
    if (count > 0) {
      //count for a selected rating
      specCounts.set(stat.specName + " " + stat.className, { className: stat.className, specName: stat.specName, count });
    }
  }
  //sorts the specs by count descending and stores each spec in an array for the rows
  const sortedSpecs = [...specCounts.values()].sort((a, b) => b.count - a.count);
  const totalPlayers = sortedSpecs.reduce((total, s) => total + s.count, 0);

  const classCounts = new Map<string, number>();
  for (const s of sortedSpecs) {
    classCounts.set(s.className, (classCounts.get(s.className) ?? 0) + s.count);
  }
  //a picked class with nobody at this rating stays in the bar, so it can still be cleared
  if (selectedClass !== null && !classCounts.has(selectedClass)) {
    classCounts.set(selectedClass, 0);
  }
  const classes = [...classCounts.entries()]
    .sort((a, b) => b[1] - a[1])
    .map(([className, count]) => ({ className, count }));

  //a picked spec with nobody at this rating has no row to clear it from, so it doesn't filter anything
  let shownSpec: string | null = null;
  if (selectedSpec !== null && specCounts.has(selectedSpec)) {
    shownSpec = selectedSpec;
  }

  const isClassic = getFlavor() === "classic";
  const specRows: StatsTableRow[] = sortedSpecs
    .map((s, index) => {
      const specFullName = s.specName + " " + s.className;
      return {
        key: specFullName,
        className: s.className,
        name: <><img src={specIcon(s.className, s.specName)} alt="" /><span title={specFullName}>{specFullName}</span></>,
        role: specRole(s.className, s.specName, isClassic),
        count: s.count,
        rank: index + 1,
        barColor: ClassColor.get(s.className),
        selected: shownSpec === specFullName,
        dimmed: shownSpec !== null && shownSpec !== specFullName,
        onClick: () => SpecClick(specFullName),
      };
    })
    .filter(row => selectedClass === null || row.className === selectedClass);
  const shownPlayers = specRows.reduce((total, row) => total + row.count, 0);

  let specTitle = "All Specs";
  if (selectedClass !== null) {
    specTitle = selectedClass + " Specs";
  }

  //the race card follows the selected spec, then the selected class, and otherwise shows everyone
  let raceTitle = "All Races";
  let raceStats = specStats;
  if (shownSpec !== null) {
    raceTitle = shownSpec + " Races";
    raceStats = specStats.filter(stat => stat.specName + " " + stat.className === shownSpec);
  } else if (selectedClass !== null) {
    raceTitle = selectedClass + " Races";
    raceStats = specStats.filter(stat => stat.className === selectedClass);
  }

  const raceCounts = new Map<string, number>();
  for (const stat of raceStats) {
    //a server that hasn't been updated yet sends no races, which should leave this card empty and not crash the page
    const races = stat.racesAtRating?.[rating] ?? {};
    for (const [raceName, count] of Object.entries(races)) {
      raceCounts.set(raceName, (raceCounts.get(raceName) ?? 0) + count);
    }
  }
  const raceRows: StatsTableRow[] = [...raceCounts.entries()]
    .sort((a, b) => b[1] - a[1])
    .map(([raceName, count], index) => ({
      key: raceName,
      name: <><img src={`/RaceIcons/${raceName.toLowerCase().replace(" ", "")}-m.png`} alt="" /><span title={raceName}>{raceName}</span></>,
      count,
      rank: index + 1,
    }));
  const totalRacePlayers = raceRows.reduce((total, r) => total + r.count, 0);

  //while another ladder loads, the skeletons are as long as the lists they replace
  let skeletonClasses = 13;
  let skeletonSpecs = 40;
  let skeletonRaces = 26;
  if (isClassic) {
    skeletonClasses = 11;
    skeletonSpecs = 34;
    skeletonRaces = 13;
  }
  if (specRows.length > 0) {
    skeletonClasses = classes.length;
    skeletonSpecs = specRows.length;
    skeletonRaces = raceRows.length;
  }

  let shownBrackets = brackets();
  if (showCompositions) {
    shownBrackets = shownBrackets.filter((name) => compositionBrackets.includes(name));
  }
  //a shared compositions link can name a bracket that has none
  let compositionBracket = bracket;
  if (!compositionBrackets.includes(bracket)) {
    compositionBracket = "3v3";
  }
  let shownBracket = bracket;
  let viewValue = "stats";
  if (showCompositions) {
    shownBracket = compositionBracket;
    viewValue = "compositions";
  }

  let disabledClass = "";
  if (loading) {
    disabledClass = "div-disabled";
  }

  return (
    <div className="ladder-page stats-page">
      <div className="ladder-bar">
        <div className="activity-views">
          <SegmentedControl.Root className="slider-border" aria-label="View" value={viewValue} onValueChange={ViewClick}>
            <SegmentedControl.Item value="stats">Stats</SegmentedControl.Item>
            <SegmentedControl.Item value="compositions">Compositions</SegmentedControl.Item>
          </SegmentedControl.Root>
        </div>
        <div className="ladder-toolbar toolbar">
          <div className={disabledClass}>
            <SegmentedControl.Root className="bracket-toggle slider-border grow-0" aria-label="Bracket" value={shownBracket}>
              {shownBrackets.map((name) => (
                <SegmentedControl.Item key={name} onClick={() => BracketClick(bracketSlug(name))} value={bracketSlug(name)}>
                  {bracketLabels[name]}
                </SegmentedControl.Item>
              ))}
            </SegmentedControl.Root>
          </div>
          <div className="stats-rating" ref={ratingRef}>
            <span>Min Rating <b>{rating}</b></span>
            <Slider
              min={minRating}
              max={maxRating}
              step={ratingStep}
              value={[rating]}
              disabled={loading}
              onValueChange={([value]) => setRating(value)}
            />
          </div>
          <div className="toolbar-right">
            <RegionToggle defaultValue={URLregion ?? "us"} disabled={loading} onSelect={RegionClick} />
          </div>
        </div>
      </div>
      {showCompositions && (
        <CompositionsCard
          region={region}
          bracket={compositionBracket}
          bracketLabel={bracketLabels[compositionBracket] ?? compositionBracket}
          rating={rating}
        />
      )}
      {!showCompositions && (
        <>
          <ClassBar
            classes={classes}
            total={totalPlayers}
            selectedClass={selectedClass}
            onSelect={ClassClick}
            loading={loading}
            skeletonClasses={skeletonClasses}
          />
          <div className="stats-columns">
            <StatsTable
              className="stats-specs"
              title={specTitle}
              note={formatPlayers(shownPlayers)}
              nameHeader="Spec"
              countHeader="Players"
              rows={specRows}
              total={totalPlayers}
              max={sortedSpecs[0]?.count ?? 1}
              showRoles
              loading={loading}
              skeletonRows={skeletonSpecs}
              emptyText="No players"
            />
            <StatsTable
              className="stats-races"
              title={raceTitle}
              note={formatPlayers(totalRacePlayers)}
              nameHeader="Race"
              countHeader="Players"
              rows={raceRows}
              total={totalRacePlayers}
              max={raceRows[0]?.count ?? 1}
              loading={loading}
              skeletonRows={skeletonRaces}
              emptyText="No players"
            />
          </div>
        </>
      )}
    </div>
  );
};

export default ClassAnalytics;
