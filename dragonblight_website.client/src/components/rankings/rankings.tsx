import { useEffect, useRef, useState } from "react";
import * as Avatar from "@radix-ui/react-avatar";
import { useNavigate } from "react-router"
import "@preline/select"; // Import Preline JavaScript
import {
  Card,
  Table,
  Flex,
  Container,
  SegmentedControl,
} from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import "./rankings.css";
import "../ladder-controls/ladder-page.css";
import { ClassColor } from "../../helpers/classColorHelper";
import { useParams } from "react-router";
import ClassFilter, { ladderFilter } from "../class-filter/class-filter";
import { LadderNotice, LadderPagination, LadderSkeletonRows, MobileDetailRow, MobileDetailsDialog, RegionToggle } from "../ladder-controls/ladder-controls";
import { brackets } from "../../helpers/game-flavor";
import { SoloSpec, defaultBlitzSpec, isBlitzBracket, setShuffleSpecs, setBlitzSpecs, defaultShuffleSpec, isShuffleBracket, shuffleSpecs, blitzSpecs, SoloSpecIcon, specDisplayName } from "../../helpers/solo-bracket-specs";
import SoloSpecFilter from "../solo-spec-filter/solo-spec-filter";
import { realmName } from "../../helpers/realmNameHelper";
import { rankOneRatingClass } from "../../helpers/ratingTierHelper";
import { useCharacterRefreshes } from "../../helpers/ladder-refresh";

//the share of the season's games won, empty for a character with none
function winRate(entry: Dragonblight.PvpCharacterSummary): string {
  const won = entry.pvpEntry.season_match_statistics?.won ?? 0;
  const lost = entry.pvpEntry.season_match_statistics?.lost ?? 0;
  if (won + lost === 0) {
    return "";
  }
  return `${((won / (won + lost)) * 100).toFixed(1)}%`;
}

function Rankings() {
  //const [count, setCount] = useState(0); //store dynamic data, focus on arena ladder component
  const [ladderData, setLadderData] = useState<
    Dragonblight.PvpCharacterSummary[]
  >();
  const { URLregion, URLbracket } = useParams();
  const urlRegion = URLregion ?? "us";
  const urlBracket = URLbracket ?? "3v3";
  const [region, setRegion] = useState<string>(urlRegion);
  const [page, setPage] = useState<number>(0);
  const [bracket, setBracket] = useState<string>(urlBracket);
  //the ladder the address last named, to notice when it names another
  const [addressed, setAddressed] = useState({ region: urlRegion, bracket: urlBracket });
  //how many rows the ladder has at most, once a page that isn't full has shown where it ends
  const [ladderEnd, setLadderEnd] = useState<number | undefined>(undefined);
  const [failed, setFailed] = useState<boolean>(false);
  const navigate = useNavigate()
  const [loading, setLoading] = useState<boolean>(true);
  const [selectedClasses, setSelectedClasses] = useState<string[]>(["All Classes"]);
  const [soloClass, setSoloClass] = useState<string | null>(null);
  const [selectedSpecs, setSelectedSpecs] = useState<string[]>([]);
  const [ladders, setLadders] = useState<Dragonblight.LadderBracket[]>([]);
  const [rewards, setRewards] = useState<Dragonblight.PvpSeasonRewardWithRank[]>([]);
  const [hoveredAlts, setHoveredAlts] = useState<Dragonblight.CharacterIdentity[]>([]);
  const timeoutRef = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  //counts the ladders picked, so an answer for an earlier one can be told apart
  const request = useRef<number>(0);
  const refreshes = useCharacterRefreshes(region);
  const isSolo = isShuffleBracket(bracket) || isBlitzBracket(bracket);
  //a solo ladder takes the class filter away, and it comes back with nothing picked
  if (isSolo && (selectedSpecs.length > 0 || !selectedClasses.includes("All Classes"))) {
    setSelectedClasses(["All Classes"]);
    setSelectedSpecs([]);
  }

  function ratingClass(entry: Dragonblight.PvpCharacterSummary): string {
    return rankOneRatingClass(
      rewards,
      ladders,
      bracket,
      entry.pvpEntry.rating,
      entry.charSummary?.character_class?.name,
      entry.spec || entry.charSummary?.active_spec?.name,
      entry.pvpEntry.faction?.type
    );
  }

  const findLeaderboardAlts = async (characterName: string, realm: string) => {
    timeoutRef.current = setTimeout(async () => {
      const DragonblightClient = new Dragonblight.PvpLeaderboardClient();
      setHoveredAlts(await DragonblightClient.getLeaderboardAlts(characterName, realm, region));
    }, 150)
  };
  const handleMouseLeave = () => {
    setHoveredAlts([]);
    clearTimeout(timeoutRef.current);
  }
  function checkIfAlt(characterName: string, realm: string): string {
    const className = "h-[23px] align-middle hover:bg-gray-200/20 cursor-pointer"
    if (hoveredAlts.some(alt => alt.name == characterName && alt.realm == realm)) {
      return className + " bg-gray-500/20"
    }
    return className
  }
  //getting values that are changeable
  useEffect(() => {
    LadderData();
  }, [bracket, region, page, selectedClasses, selectedSpecs, soloClass]);
  //a character updated from its profile in another tab
  useEffect(() => {
    if (refreshes > 0) {
      UpdateLadderData();
    }
  }, [refreshes]);
  useEffect(() => {
    const DragonblightClient = new Dragonblight.PvpLeaderboardClient();
    //a failed lookup just leaves the ratings uncolored
    DragonblightClient.getPvPRewards(region).then((r) => setRewards(r ?? [])).catch(() => setRewards([]));
    //the playable classes come back in Blizzard's class order, which the class filter uses, so the solo filter sorts by it too
    Promise.all([DragonblightClient.getLadderBrackets(region), DragonblightClient.getPlayableClasses(region)]).then(
      ([result, playableClasses]) => {
        const classOrder = (playableClasses ?? []).map((c) => c.name);
        //where a class sits in that order, with any class the list doesn't have going last
        function classPosition(className: string): number {
          const position = classOrder.indexOf(className);
          if (position === -1) {
            return classOrder.length;
          }
          return position;
        }
        setLadders(result ?? [])
        const soloLadders = result?.filter((l) => isShuffleBracket(l.slug) || isBlitzBracket(l.slug)) ?? [];
        const soloSpecsFromLadders = soloLadders.map((l) => {
          const newSoloSpec: SoloSpec = {
            slug: l.slug,
            className: l.className ?? "",
            specName: l.specName ?? "",
            specId: l.specId ?? 0,
          }
          return newSoloSpec;
        })
        //classes in the same order as the class filter on the other brackets; within a class the specs keep the ladders' order
        setShuffleSpecs(soloSpecsFromLadders.filter((s) => isShuffleBracket(s.slug)).sort((a, b) => classPosition(a.className) - classPosition(b.className)));
        setBlitzSpecs(soloSpecsFromLadders.filter((s) => isBlitzBracket(s.slug)).sort((a, b) => classPosition(a.className) - classPosition(b.className)));
      });
  }, [region]);
  //another ladder or filter starts on its first page, with its length not known yet
  function backToFirstPage() {
    setPage(0);
    setLadderEnd(undefined);
  }
  //back, forward and links change the address without a click on this page's controls. Set while rendering, so
  //the new ladder is never asked for with the old one's page
  if (addressed.region !== urlRegion || addressed.bracket !== urlBracket) {
    setAddressed({ region: urlRegion, bracket: urlBracket });
    if (region !== urlRegion || bracket !== urlBracket) {
      setRegion(urlRegion);
      setBracket(urlBracket);
      setSoloClass(null);
      backToFirstPage();
    }
  }
  //when page changes, call useeffect and update the skip amount
  const handlePageChange = (page: number) => {
    setPage(page);
  };

  //changes bracket from segmented control
  function BracketClick(bracketName: string) {
    if (bracket != bracketName) {
      navigate(`/rankings/${region}/${bracketName}`, { replace: true });
      setBracket(bracketName);
      backToFirstPage();
    }
  }
  function RegionClick(regionName: string) {
    if (region != regionName) {
      navigate(`/rankings/${regionName}/${bracket}`, { replace: true });
      setRegion(regionName);
      backToFirstPage();
    }
  }

  let bracketTab = bracket;
  if (isShuffleBracket(bracket)) {
    bracketTab = "shuffle";
  } else if (isBlitzBracket(bracket)) {
    bracketTab = "blitz";
  }
  //none while the rows load
  let shownItems = 0;
  if (!loading && ladderData) {
    shownItems = ladderData.length;
  }
  //a page past the end stays in the pager, to page back from
  let totalPages: number | undefined = undefined;
  if (ladderEnd !== undefined) {
    totalPages = Math.max(Math.ceil(ladderEnd / 50), page + 1);
  }

  return (
    <div className="ladder-page">
      <div className="ladder-bar ladder-toolbar desktopWidth toolbar">

        <div className={loading ? "div-disabled" : ""}>
          <SegmentedControl.Root
            className="bracket-toggle slider-border w-[300px] grow-0"
            //every spec ladder sits under the one Shuffle or Blitz tab
            value={bracketTab}
          >
            <SegmentedControl.Item
              onClick={() => {
                BracketClick("2v2");
              }}
              value="2v2"
            >
              2v2
            </SegmentedControl.Item>
            <SegmentedControl.Item
              onClick={() => {
                BracketClick("3v3");
              }}
              value="3v3"
            >
              3v3
            </SegmentedControl.Item>
            {brackets().includes("5v5") && (
              <SegmentedControl.Item
                onClick={() => {
                  BracketClick("5v5");
                }}
                value="5v5"
              >
                5v5
              </SegmentedControl.Item>
            )}
            <SegmentedControl.Item
              onClick={() => {
                BracketClick("rbg");
              }}
              value="rbg"
            >
              RBG
            </SegmentedControl.Item>
            {brackets().includes("shuffle") && (
              <SegmentedControl.Item
                onClick={() => {
                  //stay on the chosen spec if a Shuffle ladder is already showing
                  if (!isShuffleBracket(bracket)) {
                    setSoloClass(null);
                    BracketClick(defaultShuffleSpec);
                  }
                }}
                value="shuffle"
              >
                Shuffle
              </SegmentedControl.Item>
            )}
            {brackets().includes("blitz") && (
              <SegmentedControl.Item
                onClick={() => {
                  //stay on the chosen spec if a Blitz ladder is already showing
                  if (!isBlitzBracket(bracket)) {
                    setSoloClass(null);
                    BracketClick(defaultBlitzSpec);
                  }
                }}
                value="blitz"
              >
                Blitz
              </SegmentedControl.Item>
            )}
          </SegmentedControl.Root>
        </div>
        <div className="toolbar-right">
          <RegionToggle value={region} disabled={loading} onSelect={RegionClick} />
        </div>
      </div>
      <div className="ladder-classes">
        {/* a Shuffle or Blitz ladder is a single spec, so there are no classes to filter */}
        {isSolo && (
          <SoloSpecFilter
            selected={bracket}
            onSelect={BracketClick}
            selectedClass={soloClass}
            onClassSelect={(className) => {
              setSoloClass(className);
              backToFirstPage();
            }}
            isBlitz={isBlitzBracket(bracket)}
            isShuffle={isShuffleBracket(bracket)}
          />
        )}
        {!isSolo && (
          <ClassFilter region={region} onChange={(classes, specs) => {
            setSelectedClasses(classes);
            setSelectedSpecs(specs);
            backToFirstPage();
          }} />
        )}
      </div>
      <div className="desktopWidth">
        <LadderPagination
          page={page}
          onPageChange={handlePageChange}
          totalPages={totalPages}
          size="compact"
          className=" pb-3"
          navClassName="flex justify-end grow-0"
          showCount
          shownItems={shownItems}
        />
      </div>
      <Container className="desktopWidth justify-center">
        {/* <Flex direction="column" gap="5" maxWidth="950px"> */}
        <Card className="p-0">
          <Table.Root className="tabular-nums" size="1" variant="ghost" style={{ tableLayout: "fixed", width: "100%" }}>
            <Table.Header>
              <Table.Row align="start">
                <Table.ColumnHeaderCell width="90px">Rank</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Character</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="260px">Server</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="110px">Rating</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="70px">Win</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="70px">Loss</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="80px">Win %</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="mobileOnly" width="90px">Details</Table.ColumnHeaderCell>
              </Table.Row>
            </Table.Header>

            <Table.Body>
              {loading && <LadderSkeletonRows desktopColumns={4} />}
              {/* keeps the page about as tall as it is with rows */}
              {loading && <tr aria-hidden><td className="h-[1000px]"></td></tr>}
              {/* map acts as a for loop to find character data in ladder */}
              {!loading && ladderData?.map((characterEntry, i) => (
                <Table.Row onMouseEnter={() => findLeaderboardAlts(characterEntry.charSummary?.name ?? "", characterEntry.charSummary?.realm?.slug ?? "")}
                  className={checkIfAlt(characterEntry.charSummary?.name ?? "", characterEntry.charSummary?.realm?.slug ?? "")}
                  key={"rankingsRow" + i}
                  onMouseLeave={() => handleMouseLeave()}>
                  <Table.Cell
                    onClick={() => {
                      if (characterEntry.charSummary?.name == null) {
                        return;
                      }
                      navigate(`/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`);
                    }}
                  >
                    {characterEntry.pvpEntry.rank}
                  </Table.Cell>
                  <Table.Cell
                    onClick={() => {
                      if (characterEntry.charSummary?.name == null) {
                        return;
                      }
                      navigate(`/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`);
                    }}
                  >
                    <Flex>
                      <Avatar.Root className="h-[23px] w-[23px] mr-1">
                        <Avatar.Image
                          src={(() => {
                            if (characterEntry.charSummary?.name == null) {
                              return `/unknown.png`;
                            }
                            return `/RaceIcons/${characterEntry.charSummary?.race?.name
                              ?.toLowerCase()
                              .replace(" ", "")}${characterEntry.charSummary?.gender?.name ==
                                "Female"
                                ? "-f"
                                : "-m"
                              }.png`;
                          })()}
                        />
                        <Avatar.Fallback />
                      </Avatar.Root>
                      <Avatar.Root className="h-[23px] w-[23px] mr-1">
                        <Avatar.Image
                          src={(() => {
                            if (characterEntry.charSummary?.name == null) {
                              return `/unknown.png`;
                            }
                            return `/ProfileClassIcons/${characterEntry.charSummary?.character_class?.name
                              ?.toLowerCase()
                              .replace(" ", "")}.png`;
                          })()}
                        />
                        <Avatar.Fallback />
                      </Avatar.Root>
                      <Avatar.Root className="h-[23px] w-[23px] mr-1">
                        <Avatar.Image
                          src={(() => {

                            const soloSpec = shuffleSpecs.find((s) => s.slug == bracket) ?? blitzSpecs.find((s) => s.slug == bracket);
                            if (soloSpec?.specName != "" && soloSpec?.specName != null) {
                              return SoloSpecIcon(soloSpec);
                            }
                            if (soloSpec?.specName == "") {
                              if (characterEntry.spec == null || characterEntry.spec == "" || characterEntry.charSummary?.character_class?.name == null) {
                                return `/unknown.png`;
                              }
                              return `/Specs/${characterEntry.spec?.toLowerCase()}_${characterEntry.charSummary?.character_class?.name?.toLowerCase()}.png`;
                            }
                            const specName = characterEntry.spec || characterEntry.charSummary?.active_spec?.name;
                            if (!specName || characterEntry.charSummary?.name == null) {
                              return `/unknown.png`;
                            }
                            return `/Specs/${specName.toLowerCase()}_${characterEntry.charSummary?.character_class?.name?.toLowerCase()}.png`;
                          })()}
                        />
                        <Avatar.Fallback />
                      </Avatar.Root>
                      <span
                        style={{
                          color: `${ClassColor.get(
                            characterEntry.charSummary?.character_class
                              ?.name ?? ""
                          )}`,
                        }}
                      >
                        {characterEntry.pvpEntry.character?.name}
                      </span>
                    </Flex>
                  </Table.Cell>
                  <Table.Cell
                    onClick={() => {
                      if (characterEntry.charSummary?.name == null) {
                        return;
                      }
                      navigate(`/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`);
                    }}
                    className="desktopOnly"
                  >
                    {realmName(characterEntry.charSummary?.realm ?? characterEntry.pvpEntry.character?.realm)}
                  </Table.Cell>
                  <Table.Cell
                    onClick={() => {
                      if (characterEntry.charSummary?.name == null) {
                        return;
                      }
                      navigate(`/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`);
                    }}
                    className={"desktopOnly " + ratingClass(characterEntry)}
                  >
                    {characterEntry.pvpEntry.rating}
                  </Table.Cell>
                  <Table.Cell
                    onClick={() => {
                      if (characterEntry.charSummary?.name == null) {
                        return;
                      }
                      navigate(`/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`);
                    }}
                    className="text-green-300 desktopOnly"
                  >
                    {characterEntry.pvpEntry.season_match_statistics?.won}
                  </Table.Cell>
                  <Table.Cell
                    onClick={() => {
                      if (characterEntry.charSummary?.name == null) {
                        return;
                      }
                      navigate(`/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`);
                    }}
                    className="text-red-300 desktopOnly"
                  >
                    {characterEntry.pvpEntry.season_match_statistics?.lost}
                  </Table.Cell>
                  <Table.Cell
                    onClick={() => {
                      if (characterEntry.charSummary?.name == null) {
                        return;
                      }
                      navigate(`/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`);
                    }}
                    className="desktopOnly"
                  >
                    {winRate(characterEntry)}
                  </Table.Cell>
                  <Table.Cell className="mobileOnly">
                    <MobileDetailsDialog
                      characterName={characterEntry.charSummary?.name ?? characterEntry.pvpEntry.character?.name}
                      className={characterEntry.charSummary?.character_class?.name}
                      specName={specDisplayName(
                        ladders,
                        bracket,
                        characterEntry.charSummary?.character_class?.name,
                        characterEntry.spec || characterEntry.charSummary?.active_spec?.name
                      )}
                    >
                      <MobileDetailRow label="Rank">{characterEntry.pvpEntry.rank}</MobileDetailRow>
                      <MobileDetailRow label="Rating" valueClassName={ratingClass(characterEntry)}>
                        {characterEntry.pvpEntry.rating}
                      </MobileDetailRow>
                      <MobileDetailRow label="Server">
                        {realmName(characterEntry.charSummary?.realm ?? characterEntry.pvpEntry.character?.realm)}
                      </MobileDetailRow>
                      <MobileDetailRow label="Faction">{characterEntry.charSummary?.faction?.name}</MobileDetailRow>
                      <MobileDetailRow label="Wins" valueClassName="text-green-300">
                        {characterEntry.pvpEntry.season_match_statistics?.won}
                      </MobileDetailRow>
                      <MobileDetailRow label="Losses" valueClassName="text-red-300">
                        {characterEntry.pvpEntry.season_match_statistics?.lost}
                      </MobileDetailRow>
                      <MobileDetailRow label="Win %">{winRate(characterEntry)}</MobileDetailRow>
                    </MobileDetailsDialog>
                  </Table.Cell>
                </Table.Row>
              ))}
            </Table.Body>
          </Table.Root>
          {!loading && failed && <LadderNotice text="Could Not Load" />}
          {!loading && !failed && ladderData?.length === 0 && <LadderNotice text="No Characters" />}
        </Card>
        {/* </Flex> */}
        <LadderPagination
          page={page}
          onPageChange={handlePageChange}
          totalPages={totalPages}
          size="compact"
          className="pt-1 pb-10"
          navClassName="flex justify-end"
        />
      </Container>
    </div>
  );
  function fetchLadder(): Promise<Dragonblight.PvpCharacterSummary[]> {
    const DragonblightClient = new Dragonblight.PvpLeaderboardClient();
    //a class filter left over from another bracket does not apply to a Shuffle or Blitz ladder
    if (isSolo && soloClass) {
      return DragonblightClient.getLadderFiltered(page * 50, 50, region, [soloClass], bracket);
    }
    if (isSolo || selectedClasses.includes("All Classes")) {
      //one endpoint serves every ladder: arena, RBG, each Shuffle and Blitz spec, and the combined lists
      return DragonblightClient.getLadders(page * 50, 50, region, bracket);
    }
    return DragonblightClient.getLadderFiltered(page * 50, 50, region, ladderFilter(selectedClasses, selectedSpecs), bracket);
  }
  //a page that isn't full is where the ladder ends
  function showRows(rows: Dragonblight.PvpCharacterSummary[]) {
    setLadderData(rows);
    setFailed(false);
    const end = page * 50 + rows.length;
    if (rows.length < 50) {
      setLadderEnd(end);
      return;
    }
    setLadderEnd((known) => {
      //the ladder has grown since
      if (known !== undefined && known < end) {
        return undefined;
      }
      return known;
    });
  }
  async function LadderData() {
    request.current++;
    const current = request.current;
    setLoading(true);
    setLadderData([]);
    try {
      const rows = (await fetchLadder()) ?? [];
      //another ladder was picked before this one arrived
      if (current !== request.current) {
        return;
      }
      showRows(rows);
    } catch (error) {
      console.error(error);
      if (current !== request.current) {
        return;
      }
      //no rows, and the controls work again. It says nothing about where the ladder ends
      setLadderData([]);
      setFailed(true);
    }
    setLoading(false);
  }
  //new rows take the old ones' place without the page going blank, unless another ladder was picked meanwhile
  async function UpdateLadderData() {
    const current = request.current;
    try {
      const rows = (await fetchLadder()) ?? [];
      if (current === request.current) {
        showRows(rows);
      }
    } catch {
      //the rows on screen stay
    }
  }

}

export default Rankings;
