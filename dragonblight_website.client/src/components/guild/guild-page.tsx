import { useEffect, useState } from "react";
import { Link, useParams } from "react-router";
import { Callout, Skeleton } from "@radix-ui/themes";
import { InfoCircledIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { rankOneRatingClass } from "../../helpers/ratingTierHelper";
import { emptyGuildFilter, GuildFilter, factionName, formatNumber, profilePath } from "./guild-helpers";
import { GuildBrackets, GuildMakeup, GuildMember, GuildMembers } from "./guild-members";
import { plainRealmName } from "../../helpers/realmNameHelper";
import "./guild-page.css";

//how often a guild whose specs are still being looked up is asked for again, and how many times
const specsPollMs = 6000;
const specsPollLimit = 100;

type LoadState = "loading" | "loaded" | "notFound" | "error";

//the answer for one guild, tagged with the route it was for, so moving to another guild shows
//"loading" until that guild's answer arrives
interface LoadResult {
  key: string;
  state: LoadState;
  page?: Dragonblight.GuildPage;
}

export type GuildTab = "members" | "rankings" | "makeup";

const tabLabels: Record<GuildTab, string> = {
  members: "Members",
  rankings: "Rankings",
  makeup: "Composition",
};

const tabs: GuildTab[] = ["members", "rankings", "makeup"];

export function GuildTabs(props: { tabs: GuildTab[]; tab?: GuildTab; onTab?: (tab: GuildTab) => void }) {
  return (
    <nav className="guild-tabs" aria-label="Guild">
      {props.tabs.map((tab) => (
        <button key={tab} type="button" disabled={props.onTab === undefined} aria-pressed={props.tab === tab} onClick={() => props.onTab?.(tab)}>
          {tabLabels[tab]}
        </button>
      ))}
    </nav>
  );
}

//the guild's size on one line, and after it what phones leave out
export function GuildFacts(props: { members: GuildMember[]; more: string[] }) {
  return (
    <span className="block">
      {formatNumber(props.members.length)} members
      {props.more.length > 0 && <span className="guild-meta-more"> · {props.more.join(" · ")}</span>}
    </span>
  );
}

//a loaded guild. It's keyed on the guild, so another one starts on its first tab with nothing filtered
function GuildView({ page }: { page: Dragonblight.GuildPage }) {
  const region = page.region.toLowerCase();
  const [tab, setTab] = useState<GuildTab>("members");
  const [filter, setFilter] = useState<GuildFilter>(emptyGuildFilter);
  const [rewards, setRewards] = useState<Dragonblight.PvpSeasonRewardWithRank[]>([]);
  const [ladders, setLadders] = useState<Dragonblight.LadderBracket[]>([]);

  //a failed lookup just leaves the ratings uncolored
  useEffect(() => {
    let cancelled = false;
    const client = new Dragonblight.PvpLeaderboardClient();
    client.getPvPRewards(region)
      .then((loaded) => {
        if (!cancelled) {
          setRewards(loaded ?? []);
        }
      })
      .catch(() => undefined);
    client.getLadderBrackets(region)
      .then((loaded) => {
        if (!cancelled) {
          setLadders(loaded ?? []);
        }
      })
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [region]);

  function cutoffClass(ladder: string, rating: number, className: string): string {
    return rankOneRatingClass(rewards, ladders, ladder, rating, className, undefined, page.faction);
  }

  const faction = factionName(page.faction);
  const score = page.score;
  const members: GuildMember[] = page.members.map((member) => ({ ...member, path: profilePath(region, member.realmSlug, member.name) }));
  const more: string[] = [];
  if (page.foundedAt) {
    const founded = new Date(page.foundedAt).toLocaleDateString("en-US", { month: "short", year: "numeric" });
    more.push(`Founded ${founded}`);
  }

  return (
    <div className="guild-page">
      <header className="guild-top">
        <div>
          <h1>{page.name}</h1>
          <p className="guild-meta">
            <span className="block">
              <img src={`/Factions/${faction}.png`} alt={faction} title={faction} width="24" height="24" className={"guild-faction " + faction.toLowerCase()} />
              <b>{plainRealmName(page.realmName)}</b> <small>· {region.toUpperCase()}</small>
            </span>
            <GuildFacts members={members} more={more} />
          </p>
        </div>
        {score && (
          <div className="guild-score">
            <button type="button" aria-label={`PvP score ${formatNumber(score.score)}`} onClick={() => setTab("rankings")}>
              {formatNumber(score.score)}
            </button>
            <p>
              PvP score
              <Link to={`/guild-rankings/${region}`}>#{formatNumber(score.position)} {region.toUpperCase()}</Link>
            </p>
          </div>
        )}
      </header>
      <GuildTabs tabs={tabs} tab={tab} onTab={setTab} />
      <div className="guild-view">
        {tab === "members" && (
          <GuildMembers members={members} cutoffClass={cutoffClass} filter={filter} onFilter={setFilter} />
        )}
        {tab === "rankings" && <GuildBrackets score={score} region={region} cutoffClass={cutoffClass} />}
        {tab === "makeup" && (
          <GuildMakeup
            members={members}
            onFilter={(picked) => {
              setFilter(picked);
              setTab("members");
            }}
          />
        )}
      </div>
    </div>
  );
}

export function GuildSkeleton(props: { tabs: GuildTab[] }) {
  return (
    <div className="guild-page" aria-busy="true">
      <header className="guild-top">
        <div>
          <h1><Skeleton>Guild name</Skeleton></h1>
          <p className="guild-meta">
            <span className="block"><Skeleton>Bleeding Hollow · US</Skeleton></span>
            <span className="block"><Skeleton>400 members</Skeleton></span>
          </p>
        </div>
      </header>
      <GuildTabs tabs={props.tabs} />
      <div className="guild-view">
        {[0, 1, 2, 3, 4, 5, 6, 7].map((row) => <Skeleton key={row} height="36px" mb="4"></Skeleton>)}
      </div>
    </div>
  );
}

//A retail or MoP Classic guild: its name, realm and PvP score, then its members, its brackets and
//its make-up in tabs. Route: /guild/:region/:realm/:guildSlug
function GuildPage() {
  const { region, realm, guildSlug } = useParams();
  const requestKey = `${region}/${realm}/${guildSlug}`;
  const [result, setResult] = useState<LoadResult>();

  let state: LoadState = "loading";
  let page: Dragonblight.GuildPage | undefined = undefined;
  if (result !== undefined && result.key === requestKey) {
    state = result.state;
    page = result.page;
  }

  useEffect(() => {
    let cancelled = false;
    let timer: number | undefined = undefined;

    function load(pollsLeft: number) {
      new Dragonblight.GuildClient()
        .getGuild(region, realm, guildSlug)
        .then((loaded) => {
          if (cancelled) return;
          setResult({ key: requestKey, state: "loaded", page: loaded });
          if (loaded.specsPending && pollsLeft > 0) {
            timer = window.setTimeout(() => load(pollsLeft - 1), specsPollMs);
          }
        })
        .catch((error) => {
          //a guild that is already shown stays when only its specs couldn't be asked for again
          if (cancelled || pollsLeft < specsPollLimit) return;
          showError(error);
        });
    }

    function showError(error: { status?: number }) {
      if (error?.status === 404) {
        setResult({ key: requestKey, state: "notFound" });
      } else {
        console.error(error);
        setResult({ key: requestKey, state: "error" });
      }
    }

    load(specsPollLimit);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [region, realm, guildSlug, requestKey]);

  if (state === "notFound" || state === "error") {
    let message = `${guildSlug} not found. Check the guild name, realm and region.`;
    if (state === "error") {
      message = "Couldn't load this guild: Blizzard's API didn't answer. Try again in a minute.";
    }
    return (
      <Callout.Root color="red">
        <Callout.Icon>
          <InfoCircledIcon />
        </Callout.Icon>
        <Callout.Text className="text-white txt-shadow">{message}</Callout.Text>
      </Callout.Root>
    );
  }
  if (state === "loaded" && page) {
    return <GuildView key={requestKey} page={page} />;
  }
  return <GuildSkeleton tabs={tabs} />;
}

export default GuildPage;
