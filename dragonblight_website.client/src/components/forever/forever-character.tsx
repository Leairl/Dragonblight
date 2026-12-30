import { ComponentProps, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router";
import { Button, Callout, Card, Flex, SegmentedControl, Skeleton } from "@radix-ui/themes";
import { InfoCircledIcon, ReloadIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { findSlotItem, getEnchant, getEnchantName, itemTooltipParams } from "../../helpers/equipmentHelper";
import { wowheadUrl } from "../../helpers/game-flavor";
import { specDisplayName, specIcon } from "../../helpers/forever-names";
import ForeverProfessions from "./forever-professions/forever-professions";
import ForeverOptimize from "./forever-optimize/forever-optimize";
import ForeverPvp from "./forever-pvp/forever-pvp";
import ForeverCharacterStats, { EmptyCharacterStats } from "./forever-character-stats/forever-character-stats";
import ForeverReputations from "./forever-reputations/forever-reputations";
import ForeverAchievements from "./forever-achievements/forever-achievements";
import ForeverCollections from "./forever-collections/forever-collections";
import { foreverClient, markForeverRefreshed, prefetchForeverTab } from "./forever-data";
import "../profile/profile.css";
import { openWowhead } from "../../helpers/wowhead-style";
import WowheadStyleTooltip from "./wowhead-style-tooltip";
import TapPopover from "../tap-popover/tap-popover";
import ForeverTalents from "./forever-talents";
import ForeverAlts from "./forever-alts";
import { prefetchAlts, selectAlts } from "../profile/profile-alts/use-alts";
import "../profile/profile-equipment/profile-equipment.css";
import EnchantName from "../profile/enchant-name";
import ProfileSearch from "../profile/profile-search";
import Portrait, { PortraitSkeleton } from "../profile/portrait";
import SupporterBadge from "../profile/supporter-badge";
import { useIsDeveloper, useIsSupporter } from "../profile/use-account-badge";
import DeveloperBadge from "../profile/developer-badge";
import { useProfileViews } from "../profile/use-profile-views";
import CharacterSilhouette from "../profile/character-silhouette";
import HiddenLabel from "../profile/hidden-label";
import { useMediaQuery } from "../../helpers/useMediaQuery";
import { characterRender } from "../../helpers/character-render";
import ClassStage from "../class-stage/class-stage";
import "./forever-character.css";
declare const $WowheadPower: { refreshLinks: () => void } | undefined;

type LoadState = "loading" | "loaded" | "notFound" | "error";

// The answer for one character, tagged with the route it was for, so a page that moves to
// another character shows "loading" until that character's answer arrives.
interface LoadResult {
  key: string;
  state: LoadState;
  page?: Dragonblight.ForeverCharacterPage;
}

// Paperdoll slots, by the slot numbers in equipmentHelper's slotName, in the order the
// retail and classic profile draws them. Forever adds the ranged slot that MoP removed.
const leftSlots: number[] = [1, 2, 3, 15, 5, 4, 19, 9, 16];
const rightSlots: number[] = [10, 6, 7, 8, 11, 12, 13, 14, 17, 18];

const slotIconPath = "/slot-icons/Ui-paperdoll-slot-";
const emptySlotIcons: Record<number, string> = {
  1: slotIconPath + "head.webp",
  2: slotIconPath + "neck.webp",
  3: slotIconPath + "shoulder.webp",
  4: slotIconPath + "shirt.webp",
  5: slotIconPath + "chest.webp",
  6: slotIconPath + "waist.webp",
  7: slotIconPath + "legs.webp",
  8: slotIconPath + "feet.webp",
  9: slotIconPath + "wrists.webp",
  10: slotIconPath + "hands.webp",
  11: slotIconPath + "finger.webp",
  12: slotIconPath + "finger.webp",
  13: slotIconPath + "trinket.webp",
  14: slotIconPath + "trinket.webp",
  15: slotIconPath + "chest.webp", // cloak has no icon of its own
  16: slotIconPath + "mainhand.webp",
  17: slotIconPath + "secondaryhand.webp",
  18: slotIconPath + "ranged.webp",
  19: slotIconPath + "tabard.webp",
};


function mainRender(page: Dragonblight.ForeverCharacterPage | undefined): string | undefined {
  const asset = page?.media?.assets?.find((a) => a.key === "main-raw");
  return asset?.value;
}

// The enchant under an item, linked to Wowhead. An armor kit isn't: Wowhead's Forever data has 0
// for every kit's values ("Attack Power value by 0"), so it opens a tooltip with Blizzard's own
// line for the enchant ("Attack Power +4 and Armor +16") instead.
function EnchantLine(props: { item: Dragonblight.EquippedItem; className: string }) {
  const enchant = getEnchant(props.item);
  const sourceName = enchant?.source_item?.name ?? "";
  if (enchant && sourceName.endsWith("Armor Kit")) {
    let shown = enchant.display_string ?? "";
    if (shown.startsWith("Enchanted: ")) {
      shown = shown.substring("Enchanted: ".length);
    }
    return (
      <TapPopover
        side="top"
        passThrough
        triggerClassName={`${props.className} forever-kit-enchant`}
        contentClassName="wowhead-style-popover"
        onActivate={() => openWowhead(wowheadUrl(`item=${enchant.source_item?.id}`))}
        trigger={<div className="green_text"><EnchantName name={getEnchantName(props.item)} /></div>}
      >
        <WowheadStyleTooltip name={sourceName} effect={shown} />
      </TapPopover>
    );
  }
  return (
    <a className={props.className} href={wowheadUrl(`item=${enchant?.source_item?.id}`)}>
      <div className="green_text"><EnchantName name={getEnchantName(props.item)} /></div>
    </a>
  );
}

// One paperdoll slot, drawn like the retail and classic profile's: the icon on the outer
// edge, the item name beside it and its enchant in green underneath (armor kits and
// patches show up here too). Wowhead fills in the icon and colors the name.
function SlotRow(props: { slot: number; right: boolean; equipment: Dragonblight.CharacterEquipmentSummary | undefined }) {
  const item = findSlotItem(props.equipment, props.slot);
  let rowClass = "itemSlotRow";
  let iconClass = "slot-icon-background";
  let nameClass = "item-name";
  let enchantClass = "item-enchant";
  if (props.right) {
    rowClass = "right-itemslot-row itemSlotRow";
    iconClass = "aligned-right slot-icon-background";
    nameClass = "align-right-name item-name";
    enchantClass = "align-right-name item-enchant";
  }
  const background = { backgroundImage: `url(${emptySlotIcons[props.slot]})` };

  if (item === undefined) {
    return (
      <div className={rowClass} data-slot={props.slot}>
        <a className={iconClass} style={background}></a>
        <div className="item-details "></div>
      </div>
    );
  }
  return (
    <div className={rowClass} data-slot={props.slot}>
      <a className={iconClass} style={background} href={wowheadUrl(`item=${item.item?.id}`)} rel={itemTooltipParams(item)}></a>
      <div className="item-details ">
        <a className={nameClass} href={wowheadUrl(`item=${item.item?.id}`)} data-wowhead={itemTooltipParams(item)}>
          {item.name}
        </a>
        <EnchantLine item={item} className={enchantClass} />
      </div>
    </div>
  );
}

// A slot while the character loads, drawn exactly as the retail and classic profile's
// getSlotSkeleton draws it: the empty-slot icon behind a skeleton frame, then placeholder
// lines for the item name and its enchant.
function SkeletonSlotRow(props: { slot: number; right: boolean }) {
  let rowClass = "itemSlotRow";
  let iconClass = "slot-icon-background";
  let nameClass = "item-name";
  let enchantClass = "item-enchant";
  if (props.right) {
    rowClass = "right-itemslot-row itemSlotRow";
    iconClass = "aligned-right slot-icon-background";
    nameClass = "align-right-name item-name";
    enchantClass = "align-right-name item-enchant float-end";
  }
  return (
    <div className={rowClass} data-slot={props.slot}>
      <a className={iconClass} style={{ backgroundImage: `url(${emptySlotIcons[props.slot]})` }}>
        <Skeleton>
          <div className="slot-icon-box">
            <img className="slot-icon" src={"data:image/gif;base64,R0lGODlhAQABAAD/ACwAAAAAAQABAAACADs="} />
          </div>
        </Skeleton>
      </a>
      <div className="item-details ">
        <a className={nameClass}>
          <Skeleton width={"200px"} height={"15px"}></Skeleton>
        </a>
        <a className={enchantClass}>
          <Skeleton className="block mt-1" width={"100px"} height={"15px"}></Skeleton>
        </a>
      </div>
    </div>
  );
}

// The guild's slug, e.g. "olympus-iv". Profiles cached before guilds carried their slug don't
// have it, but the guild's link always ends in it: .../data/wow/guild/olympus-iv?namespace=...
function guildSlugOf(guild: Dragonblight.GuildReference | null | undefined): string {
  // a character with no guild comes back as "guild": null, not without the field
  if (guild === undefined || guild === null) {
    return "";
  }
  if (guild.slug) {
    return guild.slug;
  }
  const href = guild.key?.href;
  if (!href) {
    return "";
  }
  const path = new URL(href).pathname;
  return decodeURIComponent(path.substring(path.lastIndexOf("/") + 1));
}

// "joe-gun" as "Joe Gun", for roster records saved before they kept the name and surname
function nameFromSlug(slug: string): string {
  return slug
    .split("-")
    .map((part) => part.charAt(0).toUpperCase() + part.slice(1))
    .join(" ");
}

// The tabs that load their own data, which starts as soon as the pointer or keyboard reaches the tab.
// PvP isn't a tab: it sits under the gear on the Profile tab.
const dataTabs = [["talents", "Talents"], ["optimize", "Optimize"], ["professions", "Professions"], ["reputations", "Reputations"], ["achievements", "Achievements"], ["collections", "Collections"]] as const;

// The tab in the URL, or gear (the Profile tab) when there is none or it isn't one of the tabs, which
// includes old /pvp links.
function foreverTab(urlTab: string | undefined) {
  if (dataTabs.some(([value]) => value === urlTab)) {
    return urlTab!;
  }
  return "gear";
}

// The portrait, with the Refresh button after whatever children it is given. Refresh drops everything the
// server has cached for the character, then reloads the page, since each tab loads its own data.
function ForeverHeader({ children, ...about }: Omit<ComponentProps<typeof Portrait>, "message">) {
  const { region, characterSlug } = useParams();
  const [refreshing, setRefreshing] = useState(false);
  const [refreshMessage, setRefreshMessage] = useState("");

  async function refreshCharacter() {
    if (!region || !characterSlug) {
      return;
    }
    setRefreshing(true);
    setRefreshMessage("");
    try {
      await foreverClient.refreshCharacter(region, characterSlug);
      markForeverRefreshed(region, characterSlug);
      window.location.reload();
    } catch (e) {
      //429: the server allows one refresh per character every few minutes
      if ((e as Dragonblight.ApiException)?.status === 429) {
        setRefreshMessage("Refreshed recently, try again in a few minutes");
      } else {
        setRefreshMessage("Refresh failed");
      }
      setRefreshing(false);
    }
  }

  let reloadIconClass = "";
  if (refreshing) {
    reloadIconClass = "animate-spin";
  }
  return (
    <Portrait {...about} message={refreshMessage}>
      {children}
      <Button variant="soft" color="gray" size="1" disabled={refreshing} onClick={refreshCharacter}>
        <ReloadIcon className={reloadIconClass} aria-hidden /> Refresh
      </Button>
    </Portrait>
  );
}

// The header's class, spec, race and faction icons. The spec is the talent tree the character has put
// the most points in, and is left out when they've spent none or Blizzard didn't say.
function headerIcons(className: string, specName: string | null | undefined, raceAndGender: string | undefined, faction: string | undefined): string[] {
  const icons = [`/ProfileClassIcons/${className.toLowerCase().replace(" ", "")}.png`];
  if (specName && className) {
    icons.push(specIcon(specDisplayName(specName), className));
  }
  if (raceAndGender) {
    icons.push(`/RaceIcons/${raceAndGender.toLowerCase().split(" ").join("")}.png`);
  }
  icons.push(`/ProfileFactions/${faction}.png`);
  return icons;
}

function guildLink(region: string | undefined, guildSlug: string, guildName: string | undefined) {
  if (!guildName || guildSlug === "") {
    return null;
  }
  return (
    <Link to={`/guild/${region}/${encodeURIComponent(guildSlug)}`} className="hover:underline">
      {`<${guildName}>`}
    </Link>
  );
}

function CharacterTabs(props: { unavailable?: boolean }) {
  const { region, characterSlug, urlTab } = useParams();
  const navigate = useNavigate();
  let tab = foreverTab(urlTab);
  if (props.unavailable) {
    tab = "gear";
  }
  return (
    <div className="button-row" inert={props.unavailable}>
      <SegmentedControl.Root className="forever-character-tabs" value={tab} onValueChange={(value) => {
        navigate(`/character/${region}/${encodeURIComponent(characterSlug ?? "")}${value === "gear" ? "" : `/${value}`}`, { replace: true });
      }}>
        <SegmentedControl.Item value="gear">Profile</SegmentedControl.Item>
        {dataTabs.map(([value, label]) => (
          <SegmentedControl.Item key={value} value={value} onPointerEnter={() => prefetchForeverTab(value, region, characterSlug)}
            onFocus={() => prefetchForeverTab(value, region, characterSlug)}>{label}</SegmentedControl.Item>
        ))}
      </SegmentedControl.Root>
    </div>
  );
}

// What a tab shows that needs nothing from the character's profile, or null for the others.
function tabContent(tab: string, requestKey: string) {
  if (tab === "professions") {
    return <ForeverProfessions key={requestKey} />;
  }
  if (tab === "reputations") {
    return <ForeverReputations key={requestKey} />;
  }
  if (tab === "achievements") {
    return <ForeverAchievements key={requestKey} />;
  }
  if (tab === "collections") {
    return <ForeverCollections key={requestKey} />;
  }
  return null;
}

// The gear while it loads, the same layout the retail and classic profile shows
function PaperdollSkeleton() {
  return (
    <div>
      <Flex className="flex-row items-center">
        <div className="flex-1"></div>
      </Flex>
      <div className="paperdoll pt-2">
        <div className="paperdoll-column paperdoll-left">
          {leftSlots.map((slot) => (
            <SkeletonSlotRow key={slot} slot={slot} right={false} />
          ))}
        </div>
        <Skeleton width="0px"></Skeleton>
        <Skeleton className="model-skeleton mx-auto mt-1" width="350px" height="500px"></Skeleton>
        <div className="paperdoll-column paperdoll-right">
          {rightSlots.map((slot) => (
            <SkeletonSlotRow key={slot} slot={slot} right={true} />
          ))}
        </div>
      </div>
    </div>
  );
}

// A character Blizzard's API has no profile for, drawn from what the stats crawl last saw of them in a
// guild roster. The player may hide it, or Blizzard hasn't published it yet: its answer is the same.
// The page is the blurred one retail and classic have for such a character, whichever tab was asked for.
// Rosters carry no gender, so there is no race icon.
function RosterOnlyCharacter(props: { character: Dragonblight.ForeverStatsCharacter }) {
  const c = props.character;
  let fullName = `${c.name} ${c.surname}`;
  if (c.name === "") {
    fullName = nameFromSlug(c.slug);
  }
  let factionName = "Alliance";
  if (c.faction === "HORDE") {
    factionName = "Horde";
  }
  return (
    <div className="profile-page not-found hidden-page grid">
      <ProfileSearch />
      <CharacterTabs unavailable />
      <div className="flex-wrap flex flex-row justify-center">
        <div className="flex flex-col">
          <div className="page-container not-found">
            <div className="center-column">
              <ForeverHeader
                name={fullName}
                realm={c.rulesetName}
                picture=""
                awardCount={0}
                color={ClassColor.get(c.className)}
                guild={<span className="hidden-guild">
                  {guildLink(c.region, c.guildSlug, c.guildName)}
                  <HiddenLabel text="Profile unavailable" />
                </span>}
                level={c.level}
                icons={headerIcons(c.className, c.specName, undefined, factionName)}
              />
              <Card className="paperdoll-card stage-card overflow-visible">
                <PaperdollSkeleton />
                <CharacterSilhouette name={fullName} raceName={c.raceName} src={characterRender(c.region, undefined, c.characterId)} neutral />
              </Card>
            </div>
          </div>
        </div>
        <EmptyCharacterStats />
      </div>
    </div>
  );
}

// The blurred page retail and classic show too, with the message over it
function CharacterNotFound(props: { message: string }) {
  return (
    <div className="profile-page not-found grid">
      <ProfileSearch />
      <CharacterTabs unavailable />
      <div className="flex-wrap flex flex-row justify-center">
        <div className="flex flex-col">
          <div className="page-container not-found">
            <div className="not-found-overlay">
              <Callout.Root color="red">
                <Callout.Icon>
                  <InfoCircledIcon />
                </Callout.Icon>
                <Callout.Text className="text-white txt-shadow">{props.message}</Callout.Text>
              </Callout.Root>
            </div>
            <div className="center-column">
              <PortraitSkeleton />
              <Card className="paperdoll-card stage-card overflow-visible">
                <PaperdollSkeleton />
              </Card>
            </div>
          </div>
        </div>
        <EmptyCharacterStats />
      </div>
    </div>
  );
}

// A WoW: Forever character, laid out like the retail and classic profile: a header card
// with the character's icons and name, then the paperdoll with gear down both sides.
// Route: /character/:region/:characterSlug/:urlTab?, where the slug is "name-surname" and the
// tab is left out for gear.
function ForeverCharacter() {
  const { region, characterSlug, urlTab } = useParams();
  const views = useProfileViews(region, characterSlug);
  const isPhone = useMediaQuery("(max-width: 800px)");
  // Forever has no realms, so the character's slug goes in the server's place too
  const isDeveloper = useIsDeveloper(region, characterSlug, characterSlug);
  const isSupporter = useIsSupporter(region, characterSlug, characterSlug);
  const tab = foreverTab(urlTab);
  const requestKey = `${region}/${characterSlug}`;
  const [result, setResult] = useState<LoadResult>();

  let state: LoadState = "loading";
  let page: Dragonblight.ForeverCharacterPage | undefined = undefined;
  if (result !== undefined && result.key === requestKey) {
    state = result.state;
    page = result.page;
  }

  useEffect(() => {
    let cancelled = false;
    // Forever has no realms, so the character's slug goes in the server's place too
    selectAlts(region ?? "", characterSlug ?? "", characterSlug ?? "");
    foreverClient
      .getCharacter(region, characterSlug)
      .then((loaded) => {
        if (cancelled) return;
        setResult({ key: requestKey, state: "loaded", page: loaded });
        if (loaded?.profile) {
          prefetchAlts(region ?? "", characterSlug ?? "", characterSlug ?? "");
        }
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
  }, [region, characterSlug, requestKey]);

  // Wowhead adds each item link's icon and quality colour once the link is in the page. Item names
  // are transparent until it does. Switching to another tab removes the gear links and switching back
  // puts new ones in, so this runs again whenever the tab changes, not just when the data arrives.
  useEffect(() => {
    if (tab === "gear" && page?.equipment && typeof $WowheadPower !== "undefined") {
      $WowheadPower.refreshLinks();
    }
  }, [page, tab]);

  if (state === "notFound" || state === "error") {
    let message = `${nameFromSlug(characterSlug ?? "")} not found`;
    if (state === "error") {
      message = "Blizzard's API didn't answer";
    }
    return <CharacterNotFound message={message} />;
  }

  // Blizzard's API had no profile, but the stats crawl has seen the character in a guild roster
  const rosterCharacter = page?.rosterCharacter;
  if (state === "loaded" && !page?.profile && rosterCharacter) {
    return <RosterOnlyCharacter character={rosterCharacter} />;
  }

  const profile = page?.profile;
  const equipment = page?.equipment ?? undefined;
  const render = mainRender(page);
  // a phone shows the gear without the character
  let stageRender = render;
  if (isPhone) {
    stageRender = undefined;
  }
  const className = profile?.character_class?.name ?? "";
  let gender = "-m";
  if (profile?.gender?.name === "Female") {
    gender = "-f";
  }
  const guildSlug = guildSlugOf(profile?.guild);
  let content = tabContent(tab, requestKey);
  if (tab === "talents") {
    content = <ForeverTalents key={requestKey} region={region ?? ""} characterSlug={characterSlug ?? ""} className={className} />;
  } else if (tab === "optimize") {
    content = <ForeverOptimize key={requestKey} />;
  }

  const onFirstTab = tab === "gear";
  let header = null;
  if (state === "loaded" && profile) {
    header = (
      <ForeverHeader
        name={`${profile.name} ${profile.surname}`}
        realm={profile.ruleset?.name}
        picture={render ?? ""}
        color={ClassColor.get(className)}
        guild={guildLink(region, guildSlug, profile.guild?.name)}
        level={profile.level}
        itemLevel={profile.equipped_item_level}
        views={views}
        icons={headerIcons(className, page?.specName, `${profile.race?.name ?? ""}${gender}`, profile.faction?.name)}
        awards={<>
          {isDeveloper && <DeveloperBadge />}
          {isSupporter && <SupporterBadge />}
        </>}
        awardCount={Number(isDeveloper) + Number(isSupporter)}
      >
        <ForeverAlts key={requestKey} region={region ?? ""} characterSlug={characterSlug ?? ""} />
      </ForeverHeader>
    );
  }

  return (
    <div className="profile-page grid">
      <ProfileSearch />
      <CharacterTabs />
      <div className="flex-wrap flex flex-row justify-center">
        <div className="flex flex-col">
          <div className="page-container">
            <div className="center-column">
              {state === "loading" && <PortraitSkeleton />}
              {header}
              {content && <Card className="talent-row border-card">{content}</Card>}
              {onFirstTab && <>
              <Card className="paperdoll-card stage-card overflow-visible border-card">
                <ClassStage className={className} raceName={profile?.race?.name} render={stageRender} loading={state === "loading"} />
                {state === "loading" && <PaperdollSkeleton />}
                {state === "loaded" && (
                  <div className="paperdoll pt-2">
                    <div className="paperdoll-column">
                      {leftSlots.map((slot) => (
                        <SlotRow key={slot} slot={slot} right={false} equipment={equipment} />
                      ))}
                    </div>
                    <div className="model3dx"></div>
                    <div className="paperdoll-column">
                      {rightSlots.map((slot) => (
                        <SlotRow key={slot} slot={slot} right={true} equipment={equipment} />
                      ))}
                    </div>
                  </div>
                )}
              </Card>
              {/* the Profile tab: gear, then PvP */}
              <Card className="talent-row border-card">
                <ForeverPvp key={requestKey} faction={profile?.faction?.type} />
              </Card>
              </>}
            </div>
          </div>
        </div>
        <ForeverCharacterStats key={requestKey} />
      </div>
    </div>
  );
}

export default ForeverCharacter;
