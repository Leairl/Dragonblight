import { useEffect, useState } from "react";
import { useParams } from "react-router";
import { Callout } from "@radix-ui/themes";
import { InfoCircledIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { specDisplayName } from "../../helpers/forever-names";
import { emptyGuildFilter, GuildFilter, factionName } from "../guild/guild-helpers";
import { GuildMakeup, GuildMember, GuildMembers } from "../guild/guild-members";
import { GuildFacts, GuildSkeleton, GuildTab, GuildTabs } from "../guild/guild-page";
import "../guild/guild-page.css";

type LoadState = "loading" | "loaded" | "notFound" | "error";

// The answer for one guild, tagged with the route it was for, so moving to another guild shows
// "loading" until that guild's answer arrives.
interface LoadResult {
  key: string;
  state: LoadState;
  page?: Dragonblight.ForeverGuildPage;
}

//Forever has no ladders, so there is no Rankings tab
const tabs: GuildTab[] = ["members", "makeup"];

//a loaded guild. It's keyed on the guild, so another one starts on its first tab with nothing filtered
function ForeverGuildView({ page }: { page: Dragonblight.ForeverGuildPage }) {
  const [tab, setTab] = useState<GuildTab>("members");
  const [filter, setFilter] = useState<GuildFilter>(emptyGuildFilter);
  const faction = factionName(page.faction);
  const members: GuildMember[] = page.members.map((member) => ({
    path: `/character/${page.region}/${encodeURIComponent(member.slug)}`,
    name: `${member.name} ${member.surname}`,
    rank: member.rank,
    level: member.level,
    className: member.className,
    raceName: member.raceName,
    specName: specDisplayName(member.specName),
  }));

  return (
    <div className="guild-page">
      <header className="guild-top">
        <div>
          <h1>{page.name}</h1>
          <p className="guild-meta">
            <span className="block">
              <img src={`/Factions/${faction}.png`} alt={faction} title={faction} width="24" height="24" className={"guild-faction " + faction.toLowerCase()} />
              <b>{page.rulesetName}</b> <small>· {page.region.toUpperCase()}</small>
            </span>
            <GuildFacts members={members} more={[]} />
          </p>
        </div>
      </header>
      <GuildTabs tabs={tabs} tab={tab} onTab={setTab} />
      <div className="guild-view">
        {tab === "members" && <GuildMembers members={members} filter={filter} onFilter={setFilter} />}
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

// A WoW: Forever guild, laid out like a retail one without the ratings.
// Route: /forever/guild/:region/:guildSlug
function ForeverGuild() {
  const { region, guildSlug } = useParams();
  const requestKey = `${region}/${guildSlug}`;
  const [result, setResult] = useState<LoadResult>();

  let state: LoadState = "loading";
  let page: Dragonblight.ForeverGuildPage | undefined = undefined;
  if (result !== undefined && result.key === requestKey) {
    state = result.state;
    page = result.page;
  }

  useEffect(() => {
    let cancelled = false;
    new Dragonblight.ForeverGuildClient()
      .getGuild(region, guildSlug)
      .then((loaded) => {
        if (cancelled) return;
        setResult({ key: requestKey, state: "loaded", page: loaded });
      })
      .catch((error) => {
        if (cancelled) return;
        if (error?.status === 404) {
          setResult({ key: requestKey, state: "notFound" });
        } else {
          console.error(error);
          setResult({ key: requestKey, state: "error" });
        }
      });
    return () => {
      cancelled = true;
    };
  }, [region, guildSlug, requestKey]);

  if (state === "notFound" || state === "error") {
    let message = `${guildSlug} not found. Check the guild name and region.`;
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
    return <ForeverGuildView key={requestKey} page={page} />;
  }
  return <GuildSkeleton tabs={tabs} />;
}

export default ForeverGuild;
