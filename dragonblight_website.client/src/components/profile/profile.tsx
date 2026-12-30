import React, { FC, useEffect, useState } from 'react';
import ProfileEquipment from './profile-equipment/profile-equipment';
import ProfileRating from './profile-rating/profile-rating';
import ProfileTitleRows from './profile-title-rows/profile-title-rows';
import ProfileStats from './profile-stats/profile-stats';
import ProfileExperience from './profile-experience/profile-experience';
import { Dragonblight } from '../../clients/Dragonblight';
import { useNavigate, useParams } from 'react-router';
import { getFlavor } from '../../helpers/game-flavor';
import { Flex, Text, SegmentedControl, Switch, Callout, Button } from '@radix-ui/themes';
import "./profile.css"
import { useCookies } from 'react-cookie';
import { InfoCircledIcon, ReloadIcon, ColumnsIcon } from "@radix-ui/react-icons";
import { getPvpItemLevels } from '../../helpers/pvpItemLevel';
import ItemLevelToggle from '../item-level-toggle/item-level-toggle';
import { useMediaQuery } from '../../helpers/useMediaQuery';
import { announceCharacterRefresh } from '../../helpers/ladder-refresh';
import { prefetchAlts, selectAlts } from './profile-alts/use-alts';
import CharacterSilhouette from './character-silhouette';
import HiddenPortrait from './hidden-portrait';
import ProfileSearch from './profile-search';
import { characterRender } from '../../helpers/character-render';


const Profile: FC = () => {
  const [characterSummary, setcharacterSummary] = useState<Dragonblight.CharacterProfileSummary>();
  const [characterImage, setCharacterImage] = useState<string>();
  const [specName, setSpecName] = useState<string>();
  const [previousNames, setPreviousNames] = useState<Dragonblight.PreviousCharacterName[]>();
  const [characterEquipmentSummary, setCharacterEquipmentSummary] = useState<Dragonblight.CharacterEquipmentSummary>();
  const [characterNotFound, setCharacterNotFound] = useState<boolean>(false);
  const [hidden, setHidden] = useState<Dragonblight.HiddenProfile>();
  const [loading, setLoading] = useState<boolean>(true);
  const [cookies, setCookie] = useCookies(["showModelViewer"]);
  //makes sure showModelViewer is always set to true, and to use our cookies whenever we refresh (keeps the switch at the same spot)
  const [showModelViewer, setShowModelViewer] = useState(
    cookies.showModelViewer ?? false
  );
  const { region, server, characterName, urlTab } = useParams();
  const navigate = useNavigate();
  // Glyphs are a MoP Classic feature - retail removed them in Legion.
  const showGlyphs = getFlavor() === "classic";
  const [currTab, setCurrTab] = useState<string>();
  const [err, setErr] = useState<string>();
  const [refreshing, setRefreshing] = useState<boolean>(false);
  const [refreshMessage, setRefreshMessage] = useState<string>("");
  const [rewards, setRewards] = useState<Dragonblight.PvpSeasonRewardWithRank[]>([]);
  // each equipped item's PvP item level, for the PvE / PvP item level switch
  const [pvpLevels, setPvpLevels] = useState<Map<Dragonblight.EquippedItem, number>>(new Map());
  const isMobile = useMediaQuery("(max-width: 800px)");

  //drops everything the server has cached for this character, then reloads the page: each part of
  //the profile loads its own data, so a reload is what fetches all of it again from Blizzard
  async function RefreshCharacter() {
    setRefreshing(true);
    setRefreshMessage("");
    try {
      await new Dragonblight.ProfileClient().refreshCharacter(server?.replace(" ", "-"), characterName, region);
      announceCharacterRefresh(region ?? "us");
      window.location.reload();
    } catch (e) {
      //429: the server allows one refresh per character every few minutes
      setRefreshMessage((e as Dragonblight.ApiException)?.status === 429
        ? "Refreshed recently, try again in a few minutes"
        : "Refresh failed");
      setRefreshing(false);
    }
  }

  useEffect(() => {
    setCookie("showModelViewer", showModelViewer.toString(), { path: "/" });
  }, [showModelViewer, setCookie]);
  useEffect(() => {
    if (server == null || characterName == null || region == null) {
      return;
    }
    const CharacterClient = new Dragonblight.ProfileClient();
    const PvpLeaderboardClient = new Dragonblight.PvpLeaderboardClient();
    const slug = server?.replace(" ", "-")
    //a slow answer for the character before this one is dropped
    let cancelled = false;

    selectAlts(region, slug, characterName);
    //profile data displayed before equipment sequentially
    setLoading(true)
    setCharacterEquipmentSummary(undefined);
    setcharacterSummary(undefined);
    setPreviousNames(undefined);
    setHidden(undefined);
    setCharacterNotFound(false);
    setCharacterImage(undefined);
    setErr("");
    PvpLeaderboardClient.getPvPRewards(region)
      .then((r) => {
        if (!cancelled) {
          setRewards(r);
        }
      })
      .catch(() => {
        if (!cancelled) {
          setRewards([]);
        }
      });
    CharacterClient.getCharacterImage(slug, characterName, region)
      .then((imgSrc) => {
        if (!cancelled) {
          setCharacterImage(imgSrc || ""); // "": there is none
        }
      })
      .catch(() => {
        if (!cancelled) {
          setCharacterImage("");
        }
      });
    CharacterClient.getProfile(slug, characterName, region).then((data) => {
      if (cancelled) {
        return;
      }
      //an old name leads to the page of the new one, on the same tab
      if (data?.renamedTo) {
        const path = ["/profile", region, data.renamedTo.realm, data.renamedTo.name.toLowerCase()];
        if (urlTab) {
          path.push(urlTab);
        }
        navigate(path.join("/"), { replace: true });
        return;
      }
      if (data?.charSummary == null) {
        setHidden(data?.hidden);
        setCharacterNotFound(true);
        setLoading(false);
        return;
      }
      setCharacterNotFound(false);
      setcharacterSummary(data.charSummary);
      setSpecName(data.charSummary.active_spec?.name);
      setPreviousNames(data.previousNames);
      CharacterClient.getEquipment(slug, characterName, region).then((dataEquip) => {
        if (cancelled) {
          return;
        }
        setCharacterEquipmentSummary(dataEquip);
        getPvpItemLevels(dataEquip)
          .then((levels) => {
            if (!cancelled) {
              setPvpLevels(levels);
            }
          })
          .catch(() => {
            if (!cancelled) {
              setPvpLevels(new Map());
            }
          });
        setLoading(false)
        prefetchAlts(region, slug, characterName);
      }).catch(() => {
        //the rest of the page still works, with every slot empty
        if (!cancelled) {
          setLoading(false);
        }
      })
    }).catch(() => {
      if (cancelled) {
        return;
      }
      setCharacterNotFound(true);
      setLoading(false);
    });
    return () => {
      cancelled = true;
    };
  },
    [server, characterName, region])

  //updates the page to show the correct tab
  useEffect(() => {
    const tab = urlTab ?? 'gear'
    // a /glyphs link followed into retail has no pane to show
    ChangeTab(tab === 'glyphs' && !showGlyphs ? 'gear' : tab)
  }, [urlTab])



  function ChangeTab(newTab: string) {
    if (currTab == undefined) {
      return setCurrTab(newTab)
    }
    if (currTab != newTab) {
      navigate(`/profile/${region}/${server}/${characterName}/${newTab}`, { replace: true });
      setCurrTab(newTab);
    }
  }

  //the gear text fills the card on mobile, so neither the render nor the 3D model is loaded there
  let shownImage = characterImage;
  let modelViewerOn = showModelViewer;
  if (isMobile) {
    shownImage = undefined;
    modelViewerOn = false;
  }

  //a hidden character has the page of one that isn't found, with who they are on it instead of the message
  let pageClass = "profile-page grid";
  if (characterNotFound) {
    pageClass = "profile-page not-found grid";
  }
  let shownTab = currTab;
  if (characterNotFound) {
    shownTab = "gear";
  }
  let hiddenParts;
  if (hidden && !loading) {
    pageClass = "profile-page not-found hidden-page grid";
    hiddenParts = {
      header: <HiddenPortrait character={hidden} server={server ?? ""} refreshing={refreshing} refreshMessage={refreshMessage}
        onRefresh={RefreshCharacter} />,
      figure: <CharacterSilhouette name={hidden.name} raceName={hidden.race} src={characterRender(region ?? "", hidden.realmSlug, hidden.id)} />
    };
  }

  return (((err && err != "") ?
    <div className="w-[70vw]">
      <Callout.Root color="red">
        <Callout.Icon>
          <InfoCircledIcon />
        </Callout.Icon>
        <Callout.Text className="text-white txt-shadow">
          {err}
        </Callout.Text>
      </Callout.Root>
    </div>
    :
    // uses loading useState in profile.tsx, but is affected by useEffect in child profile components to allow change in display.
    <div className={pageClass}>
      <ProfileSearch />
      <div className="button-row" inert={characterNotFound}>
        <Text as="div" size="2">
          <Flex className='button-row' gap="2">
            {/* when setShowModelViewer changes, calls useEffect to use the correct ShowModelViewer on cookies*/}
            <div className={loading ? "div-disabled" : ""}>
              <SegmentedControl.Root
                className=" w-[250px] grow-0"
                value={shownTab}
                defaultValue={"gear"}
              >
                <SegmentedControl.Item
                  onClick={() => {
                    ChangeTab("gear");
                  }}
                  value="gear"
                >
                  Profile
                </SegmentedControl.Item>
                <SegmentedControl.Item
                  onClick={() => {
                    ChangeTab("talents");
                  }}
                  value="talents"
                >
                  Talents
                </SegmentedControl.Item>
                <SegmentedControl.Item
                  onClick={() => {
                    ChangeTab("alts");
                  }}
                  value="alts"
                >
                  Alts
                </SegmentedControl.Item>
                {showGlyphs && (<SegmentedControl.Item
                  onClick={() => {
                    ChangeTab("glyphs");
                  }}
                  value="glyphs"
                >
                  Glyphs
                </SegmentedControl.Item>)}
              </SegmentedControl.Root>
            </div>
            <div className='flex grow'></div>
            <div className="profile-tools flex flex-wrap items-center gap-x-4 gap-y-1">
              <ItemLevelToggle />
              {refreshMessage && <span className="self-center text-sm text-red-300">{refreshMessage}</span>}
              <Button className="self-center" variant="soft" color="gray" size="1"
                disabled={loading || characterNotFound}
                onClick={() => navigate(`/compare/${region}/${server}/${characterName}`)}>
                <ColumnsIcon /> Compare
              </Button>
              <Button className="self-center" variant="soft" color="gray" size="1"
                disabled={refreshing || loading} onClick={RefreshCharacter}>
                <ReloadIcon className={refreshing ? "animate-spin" : ""} /> Refresh
              </Button>
              {!isMobile && (
                <label className="flex items-center gap-2 self-center cursor-pointer">
                  <Switch
                    onCheckedChange={(checked) => {
                      setShowModelViewer(checked);
                    }}
                    color="jade"
                    size="2"
                    radius="full"
                    checked={showModelViewer}
                  />
                  Character Model Viewer
                </label>
              )}
            </div>
          </Flex>

        </Text>
      </div>
      <div className='flex-wrap flex flex-row justify-center'>
        <div className='flex flex-col'>
          <ProfileEquipment
            currTab={shownTab}
            hidden={hiddenParts}
            characterProfileSummary={characterSummary}
            characterEquipmentSummary={characterEquipmentSummary}
            specName={specName}
            previousNames={previousNames}
            characterImage={shownImage}
            portraitImage={characterImage}
            showModelViewer={modelViewerOn}
            pvpLevels={pvpLevels}
            loading={loading}
            characterNotFound={characterNotFound}
            rewards={rewards}
          ></ProfileEquipment>
          {/* makes the exp / rating row maintain accurate column size with profile card*/}
          {!hiddenParts && <div className='experience-rating-row flex flex-row w-0 min-w-full'>
            <ProfileExperience characterNotFound={characterNotFound}></ProfileExperience>
            <div className='profile-rating-column flex-1'>
              <ProfileRating characterNotFound={characterNotFound} characterClass={characterSummary?.character_class?.name} characterFaction={characterSummary?.faction?.type} rewards={rewards}></ProfileRating>
              <ProfileTitleRows characterNotFound={characterNotFound}></ProfileTitleRows>

            </div>
          </div>}
        </div>
        <ProfileStats characterProfileSummary={characterSummary} characterEquipmentSummary={characterEquipmentSummary} pvpLevels={pvpLevels} loading={loading} characterNotFound={characterNotFound} hidden={hiddenParts !== undefined}></ProfileStats>
      </div>
    </div>
  ))
};

export default Profile;
