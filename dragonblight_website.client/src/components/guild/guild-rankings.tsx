import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router";
import { Skeleton } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { bracketLabels } from "../../helpers/solo-bracket-specs";
import { useMediaQuery } from "../../helpers/useMediaQuery";
import { LadderNotice, LadderPagination, RegionToggle } from "../ladder-controls/ladder-controls";
import { factionName, formatNumber, guildBrackets } from "./guild-helpers";
import { plainRealmName } from "../../helpers/realmNameHelper";
import "../ladder-controls/ladder-page.css";
import "./guild-rankings.css";

const pageSize = 25;

//the answer for one page of the ladder, tagged with what it was asked for, so a change shows
//"loading" until its own answer arrives
interface LoadResult {
  key: string;
  rankings?: Dragonblight.GuildRankings; //missing when the request failed
}

//the page showing, tagged with the region it belongs to
interface PageChoice {
  region: string;
  page: number;
}

function SortHead(props: { label: string; name: string; sort: string; onSort: (name: string) => void }) {
  return (
    <button type="button" className="guild-rankings-sort" aria-pressed={props.sort === props.name} onClick={() => props.onSort(props.name)}>
      {props.label}
    </button>
  );
}

//the guild's average in a bracket; too few rated players there leaves a dash
function Average(props: { guild: Dragonblight.GuildRankingRow; bracket: string; sort: string }) {
  const average = props.guild.averages?.[props.bracket];
  let className = "guild-average";
  if (props.sort === props.bracket) {
    className += " sorted";
  }
  if (!average) {
    return <span className={className + " guild-no-average"}>—</span>;
  }
  return <span className={className}>{formatNumber(Math.round(average))}</span>;
}

function Score(props: { guild: Dragonblight.GuildRankingRow; sort: string }) {
  let className = "guild-row-score";
  if (props.sort === "score") {
    className += " sorted";
  }
  return <span className={className}>{formatNumber(props.guild.score)}</span>;
}

function GuildName(props: { guild: Dragonblight.GuildRankingRow; region: string; note: string }) {
  const guild = props.guild;
  const faction = factionName(guild.faction);
  return (
    <Link to={`/guild/${props.region}/${guild.realmSlug}/${encodeURIComponent(guild.slug)}`} className="guild-row-link">
      <span className="guild-row-name">{guild.name}</span>
      <span className="guild-row-realm">
        <img src={`/Factions/${faction}.png`} alt={faction} />
        {plainRealmName(guild.realmName)} · {props.note}
      </span>
    </Link>
  );
}

//Every ranked guild of a region, by PvP score or by its average in a bracket.
//Route: /guild-rankings/:region
function GuildRankings() {
  const params = useParams();
  let region = "us";
  if (params.region?.toLowerCase() === "eu") {
    region = "eu";
  }
  const navigate = useNavigate();
  const isPhone = useMediaQuery("(max-width: 900px)");
  const [sort, setSort] = useState("score");
  const [pageChoice, setPageChoice] = useState<PageChoice>({ region, page: 0 });
  const [result, setResult] = useState<LoadResult>();

  let page = 0;
  if (pageChoice.region === region) {
    page = pageChoice.page;
  }
  const requestKey = `${region}/${sort}/${page}`;

  useEffect(() => {
    let cancelled = false;
    new Dragonblight.GuildClient()
      .getRankings(region, sort, page * pageSize, pageSize)
      .then((rankings) => {
        if (cancelled) return;
        setResult({ key: requestKey, rankings: rankings ?? { total: 0, guilds: [] } });
      })
      .catch((error) => {
        if (cancelled) return;
        console.error(error);
        setResult({ key: requestKey });
      });
    return () => {
      cancelled = true;
    };
  }, [region, sort, page, requestKey]);

  const loading = result === undefined || result.key !== requestKey;
  const failed = !loading && result.rankings === undefined;
  let guilds: Dragonblight.GuildRankingRow[] = [];
  if (!loading) {
    guilds = result.rankings?.guilds ?? [];
  }
  //the last answer's length keeps the pager in place while the next page loads
  const totalPages = Math.max(Math.ceil((result?.rankings?.total ?? 0) / pageSize), page + 1);
  const shownBrackets = guildBrackets();

  function changeRegion(newRegion: string) {
    if (newRegion !== region) {
      navigate(`/guild-rankings/${newRegion}`, { replace: true });
    }
  }
  function changeSort(name: string) {
    setSort(name);
    setPageChoice({ region, page: 0 });
  }
  function changePage(newPage: number) {
    setPageChoice({ region, page: newPage });
    window.scrollTo(0, 0);
  }
  function ariaSort(name: string): "descending" | undefined {
    if (sort === name) {
      return "descending";
    }
    return undefined;
  }

  const skeletonRows = Array.from({ length: pageSize }, (_, row) => row);

  return (
    <div className="guild-rankings" style={{ "--guild-brackets": shownBrackets.length } as React.CSSProperties}>
      <div className="ladder-bar guild-rankings-top">
        <h1>Guild rankings</h1>
        <div className="toolbar-right">
          <RegionToggle value={region} disabled={false} onSelect={changeRegion} />
        </div>
      </div>

      {isPhone && (
        <>
          <div className="guild-rankings-heads">
            <SortHead label="Score" name="score" sort={sort} onSort={changeSort} />
            {shownBrackets.map((bracket) => (
              <SortHead key={bracket} label={bracketLabels[bracket]} name={bracket} sort={sort} onSort={changeSort} />
            ))}
          </div>
          {loading && skeletonRows.map((row) => <Skeleton key={row} height="64px" my="3"></Skeleton>)}
          <ol className="guild-rankings-list">
            {guilds.map((guild) => (
              <li key={guild.realmSlug + "/" + guild.slug}>
                <div className="guild-row-top">
                  <span className="guild-position">{guild.position}</span>
                  <GuildName guild={guild} region={region} note={`${formatNumber(guild.rated)} rated`} />
                </div>
                <Score guild={guild} sort={sort} />
                {shownBrackets.map((bracket) => <Average key={bracket} guild={guild} bracket={bracket} sort={sort} />)}
              </li>
            ))}
          </ol>
        </>
      )}

      {!isPhone && (
        <table className="guild-ladder">
          <colgroup>
            <col className="guild-col-position" />
            <col />
            <col className="guild-col-rated" />
            {shownBrackets.map((bracket) => <col key={bracket} className="guild-col-bracket" />)}
            <col className="guild-col-score" />
          </colgroup>
          <thead>
            <tr>
              <th>#</th>
              <th>Guild</th>
              <th className="number">Rated</th>
              {shownBrackets.map((bracket) => (
                <th key={bracket} className="number" aria-sort={ariaSort(bracket)}>
                  <SortHead label={bracketLabels[bracket]} name={bracket} sort={sort} onSort={changeSort} />
                </th>
              ))}
              <th className="number" aria-sort={ariaSort("score")}>
                <SortHead label="Score" name="score" sort={sort} onSort={changeSort} />
              </th>
            </tr>
          </thead>
          <tbody>
            {loading && skeletonRows.map((row) => (
              <tr key={row}>
                <td colSpan={shownBrackets.length + 4}><Skeleton height="28px"></Skeleton></td>
              </tr>
            ))}
            {guilds.map((guild) => (
              <tr key={guild.realmSlug + "/" + guild.slug}>
                <td className="guild-position">{guild.position}</td>
                <td><GuildName guild={guild} region={region} note={factionName(guild.faction)} /></td>
                <td className="number">{formatNumber(guild.rated)}</td>
                {shownBrackets.map((bracket) => (
                  <td key={bracket} className="number"><Average guild={guild} bracket={bracket} sort={sort} /></td>
                ))}
                <td className="number"><Score guild={guild} sort={sort} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {failed && <LadderNotice text="Could Not Load" />}
      {!loading && !failed && guilds.length === 0 && <LadderNotice text="No Guilds" />}

      {totalPages > 1 && (
        <LadderPagination
          page={page}
          onPageChange={changePage}
          size="compact"
          className="guild-rankings-pages"
          navClassName="flex justify-center"
          totalPages={totalPages}
        />
      )}
    </div>
  );
}

export default GuildRankings;
