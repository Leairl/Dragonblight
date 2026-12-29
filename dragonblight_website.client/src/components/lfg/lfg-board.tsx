import { useEffect, useState } from "react";
import { Callout, Select } from "@radix-ui/themes";
import * as Dialog from "@radix-ui/react-dialog";
import { Cross2Icon, MagnifyingGlassIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { errorMessage, lfgClient, postable, regionLabel } from "./lfg-helpers";
import PostingTable from "./posting-table";
import { BracketTabs, RegionMark } from "./posting-parts";
import { NewPosting } from "./my-lfg";
import ClassFilter, { all_classes, ladderFilter } from "../class-filter/class-filter";
import { LadderPagination } from "../ladder-controls/ladder-controls";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import "../ladder-controls/ladder-page.css";

const PAGE_SIZE = 24;
const ANY = "any";
//the role filter: DPS is melee and ranged together; no tanks, LFG doesn't take them
const DPS = "dps";
const roleOptions: { value: string; label: string }[] = [
  { value: ANY, label: "All roles" },
  { value: Dragonblight.LfgRole.Healer, label: "Healer" },
  { value: DPS, label: "DPS" },
  { value: Dragonblight.LfgRole.Melee, label: "Melee DPS" },
  { value: Dragonblight.LfgRole.Ranged, label: "Ranged DPS" },
];
const minimumRatings = [1400, 1600, 1800, 2100, 2400];
//how long typing pauses before the search runs
const SEARCH_DELAY = 300;

//a filter's value for the server: nothing when it's "any"
function chosen<T extends string>(value: T | typeof ANY): T | null {
  if (value === ANY) {
    return null;
  }
  return value as T;
}

//the regions the board can be narrowed to
const BOARD_REGIONS = ["us", "eu"];

//every open posting in this flavor; anyone can browse it. "Post a character" opens the form over the board for a player
//who has one to post, and My LFG for everyone else (onMine)
export default function LfgBoard({ catalog, me, onChange, onMine }: {
  catalog: Dragonblight.LfgCatalogDto | null;
  me: Dragonblight.LfgMeDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
  onMine: () => void;
}) {
  const signedIn = !!me?.signedIn;
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [bracket, setBracket] = useState<string>(ANY);
  const [role, setRole] = useState<string>(ANY);
  const [region, setRegion] = useState(ANY);
  //what the rankings' class filter picked: "Mage" for a whole class, "Priest:Discipline" for one spec; empty for everyone
  const [classFilter, setClassFilter] = useState<string[]>([]);
  //the class filter keeps its own picks, so Clear starts a fresh one
  const [classFilterReset, setClassFilterReset] = useState(0);
  const [minRating, setMinRating] = useState(ANY);
  const [sort, setSort] = useState<Dragonblight.LfgBoardSort>(Dragonblight.LfgBoardSort.Newest);
  const [page, setPage] = useState(1);
  const [board, setBoard] = useState<Dragonblight.LfgBoardDto | null>(null);
  //which request the shown board answers, so a new filter dims the old rows until its answer arrives
  const [loadedFor, setLoadedFor] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [posting, setPosting] = useState(false);

  useEffect(() => {
    const timer = setTimeout(() => setSearch(searchInput.trim()), SEARCH_DELAY);
    return () => clearTimeout(timer);
  }, [searchInput]);

  //a new filter starts again from the first page
  const filterKey = `${search}|${bracket}|${role}|${region}|${classFilter.join(",")}|${minRating}|${sort}|${signedIn}`;
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setPage(1);
  }
  //a new posting of the player's own shows up on the board
  const requestKey = `${filterKey}|${page}|${me?.postings.length ?? 0}`;
  const filtered = search !== "" || bracket !== ANY || role !== ANY || region !== ANY || classFilter.length > 0 || minRating !== ANY;

  function clear() {
    setSearchInput("");
    setSearch("");
    setBracket(ANY);
    setRole(ANY);
    setRegion(ANY);
    setMinRating(ANY);
    setClassFilter([]);
    setClassFilterReset((n) => n + 1);
  }

  useEffect(() => {
    let live = true;
    let min: number | null = null;
    if (minRating !== ANY) {
      min = Number(minRating);
    }
    let roleParam: Dragonblight.LfgRole | null = null;
    if (role !== ANY && role !== DPS) {
      roleParam = role as Dragonblight.LfgRole;
    }
    let searchParam: string | null = null;
    if (search) {
      searchParam = search;
    }
    lfgClient.board(
      chosen(bracket) as Dragonblight.LfgBracket | null,
      roleParam,
      chosen(region),
      classFilter,
      min, searchParam, role === DPS, false, sort, page, PAGE_SIZE)
      .then((b) => {
        if (live) {
          setBoard(b);
          setError(null);
          setLoadedFor(requestKey);
        }
      })
      .catch((e) => {
        if (live) {
          setError(errorMessage(e));
        }
      });
    return () => {
      live = false;
    };
  }, [search, bracket, role, region, classFilter, minRating, page, sort, requestKey]);

  const loading = loadedFor !== requestKey;
  let countText = "Players";
  if (board) {
    countText = `${board.total} players`;
    if (board.total === 1) {
      countText = "1 player";
    }
  }
  const pages = Math.max(1, Math.ceil((board?.total ?? 0) / PAGE_SIZE));
  //the class list comes from Blizzard per region; it's the same in every region, so any picked region (or US) does
  let classRegion = "us";
  if (region === "eu") {
    classRegion = "eu";
  }
  const postCharacters = postable(me?.characters ?? [], catalog);

  function post() {
    if (me?.signedIn && postCharacters.length > 0) {
      setPosting(true);
      return;
    }
    onMine();
  }

  let regionsClass = "lfg-regions";
  if (region !== ANY) {
    regionsClass += " picked";
  }
  function toggleRegion(value: string) {
    if (region === value) {
      setRegion(ANY);
      return;
    }
    setRegion(value);
  }

  return (
    <>
      <div className="lfg-bar">
        <BracketTabs value={bracket} onChange={setBracket} options={[
          { value: ANY, label: "All" },
          { value: Dragonblight.LfgBracket.TwoVsTwo, label: "2v2" },
          { value: Dragonblight.LfgBracket.ThreeVsThree, label: "3v3" },
        ]} />
        <div className={regionsClass} role="group" aria-label="Region">
          {BOARD_REGIONS.map((r) => (
            <button key={r} type="button" aria-pressed={region === r} aria-label={regionLabel(r)} onClick={() => toggleRegion(r)}>
              <RegionMark region={r} />
            </button>
          ))}
        </div>
        <button type="button" className="lfg-post" onClick={post} aria-label="Post a character">
          Post<span className="lfg-wide"> a character</span>
        </button>
      </div>

      {/* the rankings' class and spec picker, in the rankings' strip */}
      <div className="ladder-page lfg-classes">
        <ClassFilter key={classFilterReset} region={classRegion} onChange={(classes, specs) => {
          let next: string[] = [];
          if (!classes.includes(all_classes)) {
            next = ladderFilter(classes, specs);
          }
          setClassFilter(next);
        }} />
      </div>

      <div className="lfg-tools">
        <label className="lfg-find">
          <MagnifyingGlassIcon width={17} height={17} aria-hidden />
          <input type="search" placeholder="Character, realm or BattleTag" value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)} aria-label="Search players" />
        </label>
        <Pick label="Role" value={role} onChange={setRole} options={roleOptions} />
        <Pick label="Min rating" value={minRating} onChange={setMinRating} options={[
          { value: ANY, label: "Any" },
          ...minimumRatings.map((r) => ({ value: String(r), label: `${r}+` })),
        ]} />
      </div>

      <div className="lfg-summary">
        <b>{countText}</b>
        {classFilter.length > 0 && <Picked filter={classFilter} />}
        {filtered && <button type="button" className="lfg-text-link" onClick={clear}>Clear filters</button>}
        <Pick label="Sort" value={sort} onChange={(v) => setSort(v as Dragonblight.LfgBoardSort)} options={[
          { value: Dragonblight.LfgBoardSort.Newest, label: "Newest first" },
          { value: Dragonblight.LfgBoardSort.Rating, label: "Highest rating" },
        ]} />
      </div>

      {error && <Callout.Root color="red" mb="3"><Callout.Text>{error}</Callout.Text></Callout.Root>}
      {!board && !error && <div className="lfg-card lfg-empty">Loading players…</div>}
      {board?.items.length === 0 && <EmptyBoard filtered={filtered} onClear={clear} />}
      {board && board.items.length > 0 && <PostingTable postings={board.items} catalog={catalog} loading={loading} />}

      {pages > 1 && (
        <LadderPagination page={page - 1} onPageChange={(p) => setPage(p + 1)} totalPages={pages} size="compact"
          className="mt-4" navClassName="flex justify-center" />
      )}

      <Dialog.Root open={posting} onOpenChange={setPosting}>
        <Dialog.Portal>
          <Dialog.Overlay className="lfg-form-overlay" />
          <Dialog.Content className="lfg-form-dialog dark" aria-describedby={undefined}>
            <div className="flex items-center justify-between mb-3">
              <Dialog.Title className="lfg-heading">Post a character</Dialog.Title>
              <Dialog.Close className="lfg-icon-button" aria-label="Close"><Cross2Icon width={18} height={18} /></Dialog.Close>
            </div>
            <NewPosting characters={postCharacters} catalog={catalog} onChange={(next) => {
              onChange(next);
              setPosting(false);
            }} />
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </>
  );
}

//a filter as plain text: its name, then what's picked
function Pick({ label, value, onChange, options }: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  options: { value: string; label: string }[];
}) {
  return (
    <label className="lfg-pick">
      <span>{label}</span>
      <Select.Root value={value} onValueChange={onChange}>
        <Select.Trigger variant="ghost" aria-label={label} />
        <Select.Content position="popper">
          {options.map((o) => <Select.Item key={o.value} value={o.value}>{o.label}</Select.Item>)}
        </Select.Content>
      </Select.Root>
    </label>
  );
}

//the picked classes and specs as icons, beside the count they lead to
function Picked({ filter }: { filter: string[] }) {
  return (
    <span className="lfg-picked">
      {filter.map((entry) => {
        const [className, spec] = entry.split(":");
        let icon = classIcon(className);
        let title = className;
        if (spec) {
          icon = specIcon(className, spec);
          title = `${spec} ${className}`;
        }
        return <img key={entry} src={icon} alt={title} title={title} />;
      })}
    </span>
  );
}

function EmptyBoard({ filtered, onClear }: { filtered: boolean; onClear: () => void }) {
  let text = "No players yet";
  if (filtered) {
    text = "No players match";
  }
  return (
    <div className="lfg-card lfg-empty">
      <p>{text}</p>
      {filtered && <button type="button" className="lfg-button" onClick={onClear}>Clear filters</button>}
    </div>
  );
}
