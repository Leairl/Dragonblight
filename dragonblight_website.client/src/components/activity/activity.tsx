import { useEffect, useRef, useState } from "react";
import * as Avatar from "@radix-ui/react-avatar";
import { useNavigate } from "react-router";
import "@preline/select"; // Import Preline JavaScript
import {
  Card,
  Table,
  Flex,
  Container,
  SegmentedControl,
} from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import "./activity.css";
import "../ladder-controls/ladder-page.css";
import { ClassColor } from "../../helpers/classColorHelper";
import { useParams } from "react-router";
import ClassFilter, { ladderFilter } from "../class-filter/class-filter";
import { LockClosedIcon } from "@radix-ui/react-icons";
import { LadderNotice, LadderPagination, LadderSkeletonRows, MobileDetailRow, MobileDetailsDialog, RegionToggle } from "../ladder-controls/ladder-controls";
import { brackets } from "../../helpers/game-flavor";
import { realmName } from "../../helpers/realmNameHelper";
import { rankOneRatingClass } from "../../helpers/ratingTierHelper";
import { useCharacterRefreshes } from "../../helpers/ladder-refresh";
import { bracketLabels, bracketSlug, isBlitzBracket, isShuffleBracket, specDisplayName } from "../../helpers/solo-bracket-specs";

type ActivityView = "day" | "3days" | "7days" | "14days" | "month" | "recent";

//what each view is called, and its shorter name for a phone
const viewLabels: { view: ActivityView; label: string; short: string }[] = [
  { view: "day", label: "24 Hours", short: "24h" },
  { view: "3days", label: "3 Days", short: "3d" },
  { view: "7days", label: "7 Days", short: "7d" },
  { view: "14days", label: "14 Days", short: "14d" },
  { view: "month", label: "1 Month", short: "1m" },
  { view: "recent", label: "Most Recent", short: "Recent" },
];

function Activity() {
  //const [count, setCount] = useState(0); //store dynamic data, focus on arena ladder component
  const [ladderData, setLadderData] = useState<
    Dragonblight.ActivityCharacterSummary[]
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
  //each player's games over a period added up, best rating first, or every change of the last day on its own, latest first
  const [view, setView] = useState<ActivityView>("day");
  const navigate = useNavigate();
  const [loading, setLoading] = useState<boolean>(true);
  const [selectedClasses, setSelectedClasses] = useState<string[]>([
    "All Classes",
  ]);
  const [selectedSpecs, setSelectedSpecs] = useState<string[]>([]);
  const [hoveredAlts, setHoveredAlts] = useState<Dragonblight.CharacterIdentity[]>([]);
  const [ladders, setLadders] = useState<Dragonblight.LadderBracket[]>([]);
  const [isSupporter, setIsSupporter] = useState<boolean>(false);
  const [rewards, setRewards] = useState<Dragonblight.PvpSeasonRewardWithRank[]>([]);
  const [hoveredPlayer, setHoveredPlayer] = useState<Dragonblight.ActivityCharacterSummary | null>(null);
  const timeoutRef = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  //counts the lists picked, so an answer for an earlier one can be told apart
  const request = useRef<number>(0);
  const refreshes = useCharacterRefreshes(region);

  //only a supporter can open the month
  useEffect(() => {
    let ignore = false;
    new Dragonblight.SupporterClient().me()
      .then((status) => {
        if (!ignore) {
          setIsSupporter(status?.isSupporter === true);
        }
      })
      .catch(() => undefined);
    return () => {
      ignore = true;
    };
  }, []);

  //rewards and ladders only change with the region, and a failed lookup just leaves the ratings uncolored
  useEffect(() => {
    const client = new Dragonblight.PvpLeaderboardClient();
    client.getPvPRewards(region).then((r) => setRewards(r ?? [])).catch(() => setRewards([]));
    client.getLadderBrackets(region).then((l) => setLadders(l ?? [])).catch(() => setLadders([]));
  }, [region]);

  function ratingClass(entry: Dragonblight.ActivityCharacterSummary): string {
    return rankOneRatingClass(
      rewards,
      ladders,
      bracket,
      entry.currPvpEntry.rating,
      entry.charSummary?.character_class?.name,
      entry.spec || entry.charSummary?.active_spec?.name,
      entry.currPvpEntry.faction?.type
    );
  }

  //a lower rank number is better, so going up in number is the red direction
  function rankChange(entry: Dragonblight.ActivityCharacterSummary) {
    const change = entry.currPvpEntry.rank - entry.prevPvpEntry.rank;
    let colorClass = "text-green-300";
    if (change >= 0) {
      colorClass = "text-red-300";
    }
    let sign = "";
    if (change > 0) {
      sign = "+";
    }
    return <span className={colorClass}>{sign}{change}</span>;
  }

  function ratingChange(entry: Dragonblight.ActivityCharacterSummary) {
    const change = entry.currPvpEntry.rating - entry.prevPvpEntry.rating;
    let colorClass = "text-red-300";
    let sign = "";
    if (change >= 0) {
      colorClass = "text-green-300";
      sign = "+";
    }
    return <span className={colorClass}>{sign}{change}</span>;
  }

  function increasedGames(entry: Dragonblight.ActivityCharacterSummary) {
    const won = (entry.currPvpEntry?.season_match_statistics?.won ?? 0) - (entry.prevPvpEntry?.season_match_statistics?.won ?? 0);
    const lost = (entry.currPvpEntry?.season_match_statistics?.lost ?? 0) - (entry.prevPvpEntry?.season_match_statistics?.lost ?? 0);
    return { won, lost };
  }

  function queuedTogether(entry: Dragonblight.ActivityCharacterSummary) {
    //Shuffle and Blitz are solo queues, so matching wins and losses doesn't mean two players queued together
    if (hoveredPlayer == null || isShuffleBracket(bracket) || isBlitzBracket(bracket)) {
      return false;
    }
    const hovered = increasedGames(hoveredPlayer);
    if (hovered.won + hovered.lost < 4 || hoveredPlayer.charSummary?.id == entry.charSummary?.id) {
      return false;
    }
    const gained = increasedGames(entry);
    return gained.won == hovered.won && gained.lost == hovered.lost;
  }

  function rowClass(entry: Dragonblight.ActivityCharacterSummary): string {
    const className = "h-[23px] align-middle hover:bg-gray-200/20 cursor-pointer";
    if (queuedTogether(entry)) {
      return className + " bg-emerald-500/20"
    }
    else {
      if (hoveredAlts.some(alt => alt.name == entry.charSummary?.name && alt.realm == entry.charSummary?.realm?.slug)) {
        return className + " bg-gray-500/20"
      }
    }
    return className;
  }

  function hoveredPlayerAndLeaderboardAlts(entry: Dragonblight.ActivityCharacterSummary) {
    setHoveredPlayer(entry);
    findLeaderboardAlts(entry.charSummary?.name ?? "", entry.charSummary?.realm?.slug ?? "")
  }
  const findLeaderboardAlts = async (characterName: string, realm: string) => {
    timeoutRef.current = setTimeout(async () => {
      const DragonblightClient = new Dragonblight.PvpLeaderboardClient();
      setHoveredAlts(await DragonblightClient.getLeaderboardAlts(characterName, realm, region));
    }, 150)
  };
  const handleMouseLeave = () => {
    setHoveredAlts([]);
    setHoveredPlayer(null);
    clearTimeout(timeoutRef.current);
  }
  //getting values that are changeable
  useEffect(() => {
    if (selectedClasses != null && selectedClasses.length > 0) {
      LadderData();
    }
  }, [bracket, region, page, selectedClasses, selectedSpecs, view]);
  //a character updated from its profile in another tab
  useEffect(() => {
    if (refreshes > 0) {
      UpdateLadderData();
    }
  }, [refreshes]);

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
      navigate(`/activity/${region}/${bracketName}`, { replace: true });
      setBracket(bracketName);
      backToFirstPage();
    }
  }
  function RegionClick(regionName: string) {
    if (region != regionName) {
      navigate(`/activity/${regionName}/${bracket}`, { replace: true });
      setRegion(regionName);
      backToFirstPage();
    }
  }

  function ViewClick(newView: ActivityView) {
    //the month is for supporters
    if (newView == "month" && !isSupporter) {
      navigate("/support");
      return;
    }
    if (view != newView) {
      setView(newView);
      backToFirstPage();
    }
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
    <div className="ladder-page activity-page">
      <div className="ladder-bar desktopWidth">
        <div className="activity-views">
          <SegmentedControl.Root
            className="activity-view slider-border"
            value={view}
            onValueChange={(value) => ViewClick(value as ActivityView)}
          >
            {viewLabels.map((option) => {
              const locked = option.view == "month" && !isSupporter;
              let className = "";
              if (locked) {
                className = "locked";
              }
              return (
                <SegmentedControl.Item key={option.view} value={option.view} className={className}>
                  {locked && <LockClosedIcon aria-label="Supporters" />}
                  <span className="activity-view-full">{option.label}</span>
                  <span className="activity-view-short">{option.short}</span>
                </SegmentedControl.Item>
              );
            })}
          </SegmentedControl.Root>
        </div>
        <div className="ladder-toolbar toolbar">
          <div className={loading ? "div-disabled" : ""}>
            <SegmentedControl.Root
              className="bracket-toggle slider-border w-[300px] grow-0"
              value={bracket}
            >
              {brackets().map((name) => (
                <SegmentedControl.Item
                  key={name}
                  onClick={() => {
                    BracketClick(bracketSlug(name));
                  }}
                  value={bracketSlug(name)}
                >
                  {bracketLabels[name]}
                </SegmentedControl.Item>
              ))}
            </SegmentedControl.Root>
          </div>
          <div className="toolbar-right">
            <RegionToggle value={region} disabled={loading} onSelect={RegionClick} />
          </div>
        </div>
      </div>
      <div className="ladder-classes">
        <ClassFilter region={region} onChange={(classes, specs) => {
          setSelectedClasses(classes);
          setSelectedSpecs(specs);
          backToFirstPage();
        }} />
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
        <Card className="p-0">
          <Table.Root className="tabular-nums" size="1" variant="ghost" style={{ tableLayout: "fixed", width: "100%" }}>
            <Table.Header>
              <Table.Row align="start">
                <Table.ColumnHeaderCell width="120px">Rank</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell>Character</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="240px">Server</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="130px">Rating</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="70px">Win</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="70px">Loss</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="desktopOnly" width="150px">Tracked</Table.ColumnHeaderCell>
                <Table.ColumnHeaderCell className="mobileOnly" width="90px">Details</Table.ColumnHeaderCell>
              </Table.Row>
            </Table.Header>

            <Table.Body>
              {loading && <LadderSkeletonRows desktopColumns={4} />}
              {/* map acts as a for loop to find character data in ladder */}
              {ladderData?.map((characterEntry, i) => {
                return (
                  <Table.Row
                    onMouseEnter={() => hoveredPlayerAndLeaderboardAlts(characterEntry)}
                    className={rowClass(characterEntry)}
                    key={"rankingsRow" + i}
                    onMouseLeave={() => handleMouseLeave()}>
                    <Table.Cell
                      onClick={() => {
                        if (characterEntry.charSummary == null) {
                          return;
                        }
                        navigate(
                          `/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`
                        );
                      }}
                    >
                      {characterEntry.currPvpEntry.rank}{" "}
                      {rankChange(characterEntry)}
                    </Table.Cell>
                    <Table.Cell
                      onClick={() => {
                        if (characterEntry.charSummary == null) {
                          return;
                        }
                        navigate(
                          `/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`
                        );
                      }}
                    >
                      <Flex>
                        <Avatar.Root className="h-[23px] w-[23px] mr-1">
                          <Avatar.Image
                            src={(() => {
                              if (characterEntry.charSummary == null) {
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
                              if (characterEntry.charSummary == null) {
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
                              const specName = characterEntry.spec || characterEntry.charSummary?.active_spec?.name;
                              if (!specName) {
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
                          {characterEntry.currPvpEntry.character?.name}
                        </span>
                      </Flex>
                    </Table.Cell>
                    <Table.Cell
                      onClick={() => {
                        if (characterEntry.charSummary == null) {
                          return;
                        }
                        navigate(
                          `/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`
                        );
                      }}
                      className="desktopOnly"
                    >
                      {realmName(characterEntry.charSummary?.realm ?? characterEntry.currPvpEntry.character?.realm)}
                    </Table.Cell>
                    <Table.Cell
                      onClick={() => {
                        if (characterEntry.charSummary == null) {
                          return;
                        }
                        navigate(
                          `/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`
                        );
                      }}
                      className="desktopOnly"
                    >
                      <span className={ratingClass(characterEntry)}>{characterEntry.currPvpEntry.rating}</span>{" "}
                      {ratingChange(characterEntry)}
                    </Table.Cell>
                    <Table.Cell
                      onClick={() => {
                        if (characterEntry.charSummary == null) {
                          return;
                        }
                        navigate(
                          `/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`
                        );
                      }}
                      className="text-green-300 desktopOnly"
                    >
                      {(characterEntry.currPvpEntry.season_match_statistics
                        ?.won ?? 0) -
                        (characterEntry.prevPvpEntry.season_match_statistics
                          ?.won ?? 0)}
                    </Table.Cell>
                    <Table.Cell
                      onClick={() => {
                        if (characterEntry.charSummary == null) {
                          return;
                        }
                        navigate(
                          `/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`
                        );
                      }}
                      className="text-red-300 desktopOnly"
                    >
                      {(characterEntry.currPvpEntry.season_match_statistics
                        ?.lost ?? 0) -
                        (characterEntry.prevPvpEntry.season_match_statistics
                          ?.lost ?? 0)}
                    </Table.Cell>
                    <Table.Cell
                      onClick={() => {
                        if (characterEntry.charSummary == null) {
                          return;
                        }
                        navigate(
                          `/profile/${region}/${characterEntry.charSummary?.realm?.slug}/${characterEntry.charSummary?.name}`
                        );
                      }}
                      className="desktopOnly"
                    >
                      {characterEntry.time}
                    </Table.Cell>
                    <Table.Cell className="mobileOnly">
                      <MobileDetailsDialog
                        characterName={characterEntry.charSummary?.name ?? characterEntry.currPvpEntry.character?.name}
                        className={characterEntry.charSummary?.character_class?.name}
                        specName={specDisplayName(
                          ladders,
                          bracket,
                          characterEntry.charSummary?.character_class?.name,
                          characterEntry.spec || characterEntry.charSummary?.active_spec?.name
                        )}
                      >
                        <MobileDetailRow label="Rank">
                          {characterEntry.currPvpEntry.rank}
                          {rankChange(characterEntry)}
                        </MobileDetailRow>
                        <MobileDetailRow label="Rating">
                          <span className={ratingClass(characterEntry)}>{characterEntry.currPvpEntry.rating}</span>
                          {ratingChange(characterEntry)}
                        </MobileDetailRow>
                        <MobileDetailRow label="Server">
                          {realmName(characterEntry.charSummary?.realm ?? characterEntry.currPvpEntry.character?.realm)}
                        </MobileDetailRow>
                        <MobileDetailRow label="Faction">{characterEntry.charSummary?.faction?.name}</MobileDetailRow>
                        <MobileDetailRow label="Wins" valueClassName="text-green-300">
                          {increasedGames(characterEntry).won}
                        </MobileDetailRow>
                        <MobileDetailRow label="Losses" valueClassName="text-red-300">
                          {increasedGames(characterEntry).lost}
                        </MobileDetailRow>
                        <MobileDetailRow label="Tracked">{characterEntry.time}</MobileDetailRow>
                      </MobileDetailsDialog>
                    </Table.Cell>
                  </Table.Row>
                );
              })}
            </Table.Body>
          </Table.Root>
          {!loading && failed && <LadderNotice text="Could Not Load" />}
          {!loading && !failed && ladderData?.length === 0 && <LadderNotice text="No Ladder Activity" />}
        </Card>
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
  function fetchActivity(): Promise<Dragonblight.ActivityCharacterSummary[]> {
    const DragonblightClient = new Dragonblight.ActivityClient();
    if (selectedClasses.includes("All Classes")) {
      return DragonblightClient.getLadderHistory(bracket, region, page * 50, 50, view);
    }
    return DragonblightClient.getLadderHistoryFiltered(
      bracket,
      region,
      ladderFilter(selectedClasses, selectedSpecs),
      page * 50,
      50,
      view
    );
  }
  //a page that isn't full is where the ladder ends
  function showRows(rows: Dragonblight.ActivityCharacterSummary[]) {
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
      const rows = (await fetchActivity()) ?? [];
      //another view or bracket was picked before this one arrived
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
  //new rows take the old ones' place without the page going blank, unless another list was picked meanwhile
  async function UpdateLadderData() {
    const current = request.current;
    try {
      const rows = (await fetchActivity()) ?? [];
      if (current === request.current) {
        showRows(rows);
      }
    } catch {
      //the rows on screen stay
    }
  }
}

export default Activity;
