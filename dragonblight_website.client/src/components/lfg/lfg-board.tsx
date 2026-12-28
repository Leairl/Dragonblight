import { useEffect, useState } from "react";
import { Button, Callout, Flex, Select, Switch, Text, TextField } from "@radix-ui/themes";
import { MagnifyingGlassIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { errorMessage, lfgClient, postable, regionLabel } from "./lfg-helpers";
import LfgPostingCard from "./lfg-posting-card";
import LfgPlayerCard from "./lfg-player-card";
import { NewPosting } from "./my-lfg";
import ClassFilter, { all_classes, ladderFilter } from "../class-filter/class-filter";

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

//every open posting in this flavor as cards; anyone can browse it. Signed-in players with characters also get the
//posting form beside it on wide screens.
export default function LfgBoard({ catalog, me, onChange }: {
  catalog: Dragonblight.LfgCatalogDto | null;
  me: Dragonblight.LfgMeDto | null;
  onChange: (me: Dragonblight.LfgMeDto) => void;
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
  const [activeOnly, setActiveOnly] = useState(false);
  const [sort, setSort] = useState<Dragonblight.LfgBoardSort>(Dragonblight.LfgBoardSort.Newest);
  const [page, setPage] = useState(1);
  const [board, setBoard] = useState<Dragonblight.LfgBoardDto | null>(null);
  //which request the shown board answers, so a new filter dims the old cards until its answer arrives
  const [loadedFor, setLoadedFor] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<Dragonblight.LfgPostingDto | null>(null);

  useEffect(() => {
    const timer = setTimeout(() => setSearch(searchInput.trim()), SEARCH_DELAY);
    return () => clearTimeout(timer);
  }, [searchInput]);

  //a new filter starts again from the first page
  const filterKey = `${search}|${bracket}|${role}|${region}|${classFilter.join(",")}|${minRating}|${activeOnly}|${sort}|${signedIn}`;
  const [shownFor, setShownFor] = useState(filterKey);
  if (shownFor !== filterKey) {
    setShownFor(filterKey);
    setPage(1);
  }
  //a new posting of the player's own shows up on the board
  const requestKey = `${filterKey}|${page}|${me?.postings.length ?? 0}`;
  const filtered = search !== "" || bracket !== ANY || role !== ANY || region !== ANY || classFilter.length > 0 || minRating !== ANY || activeOnly;

  function clear() {
    setSearchInput("");
    setSearch("");
    setBracket(ANY);
    setRole(ANY);
    setRegion(ANY);
    setMinRating(ANY);
    setActiveOnly(false);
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
      min, searchParam, role === DPS, activeOnly, sort, page, PAGE_SIZE)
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
  }, [search, bracket, role, region, classFilter, minRating, activeOnly, page, sort, requestKey]);

  const loading = loadedFor !== requestKey;
  let countText = "Players";
  if (board) {
    countText = `${board.total} players`;
    if (board.total === 1) {
      countText = "1 player";
    }
  }
  let gridClass = "grid gap-4 @2xl:grid-cols-2 @5xl:grid-cols-3 transition-opacity";
  if (loading && board) {
    gridClass += " opacity-60";
  }
  const pages = Math.max(1, Math.ceil((board?.total ?? 0) / PAGE_SIZE));
  //the class list comes from Blizzard per region; it's the same in every region, so any picked region (or US) does
  let classRegion = "us";
  if (region === "eu") {
    classRegion = "eu";
  }
  const postCharacters = postable(me?.characters ?? [], catalog);
  const canPost = !!me?.signedIn && postCharacters.length > 0;
  let layoutClass = "grid gap-6 items-start";
  if (canPost) {
    layoutClass += " xl:grid-cols-[minmax(0,1fr)_380px]";
  }

  return (
    <div className={layoutClass}>
      <Flex direction="column" gap="4" className="min-w-0">
        {/* the same class and spec picker as the rankings */}
        <ClassFilter key={classFilterReset} region={classRegion} onChange={(classes, specs) => {
          let next: string[] = [];
          if (!classes.includes(all_classes)) {
            next = ladderFilter(classes, specs);
          }
          setClassFilter(next);
        }} />

        <div className="lfg-filters">
          <TextField.Root className="lfg-filter-search" placeholder="Search by character, realm or BattleTag…" value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)} aria-label="Search players">
            <TextField.Slot><MagnifyingGlassIcon /></TextField.Slot>
          </TextField.Root>
          <FilterSelect label="Bracket" value={bracket} onChange={setBracket} options={[
            { value: ANY, label: "All brackets" },
            { value: Dragonblight.LfgBracket.TwoVsTwo, label: "2v2" },
            { value: Dragonblight.LfgBracket.ThreeVsThree, label: "3v3" },
          ]} />
          <FilterSelect label="Role" value={role} onChange={setRole} options={roleOptions} />
          <FilterSelect label="Region" value={region} onChange={setRegion} options={[
            { value: ANY, label: "All regions" },
            ...(catalog?.regions ?? []).map((r) => ({ value: r, label: regionLabel(r) })),
          ]} />
          <FilterSelect label="Minimum rating" value={minRating} onChange={setMinRating} options={[
            { value: ANY, label: "Any" },
            ...minimumRatings.map((r) => ({ value: String(r), label: `${r}+` })),
          ]} />
          <label className="flex items-center gap-2 self-end h-8 text-sm text-white/80 cursor-pointer whitespace-nowrap">
            <Switch size="1" checked={activeOnly} onCheckedChange={setActiveOnly} />
            Active today
          </label>
        </div>

        <Flex justify="between" align="center" gap="3" wrap="wrap">
          <Text size="2" weight="medium">
            {countText}
            {filtered && <Text color="gray" weight="regular"> match your filters</Text>}
            {filtered && <Button variant="ghost" color="gray" size="1" ml="3" onClick={clear}>Clear filters</Button>}
          </Text>
          <Flex align="center" gap="2">
            <Text size="1" color="gray">Sort</Text>
            <Select.Root value={sort} onValueChange={(v) => setSort(v as Dragonblight.LfgBoardSort)} size="1">
              <Select.Trigger variant="ghost" aria-label="Sort" />
              <Select.Content position="popper">
                <Select.Item value={Dragonblight.LfgBoardSort.Newest}>Newest first</Select.Item>
                <Select.Item value={Dragonblight.LfgBoardSort.Rating}>Highest rating</Select.Item>
              </Select.Content>
            </Select.Root>
          </Flex>
        </Flex>

        {error && <Callout.Root color="red"><Callout.Text>{error}</Callout.Text></Callout.Root>}

        <div className="@container">
          {!board && !error && <div className="lfg-empty">Loading players…</div>}
          {board?.items.length === 0 && <EmptyBoard filtered={filtered} onClear={clear} />}
          {board && board.items.length > 0 && (
            <div className={gridClass}>
              {board.items.map((p) => <LfgPostingCard key={p.id} posting={p} catalog={catalog} onOpen={() => setOpen(p)} />)}
            </div>
          )}
        </div>

        {pages > 1 && (
          <Flex justify="center" align="center" gap="3">
            <Button variant="soft" color="gray" disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</Button>
            <Text size="2" color="gray">Page {page} of {pages}</Text>
            <Button variant="soft" color="gray" disabled={page >= pages} onClick={() => setPage(page + 1)}>Next</Button>
          </Flex>
        )}
      </Flex>

      {/* posting without leaving the board; on narrower screens it's on My LFG */}
      {canPost && me && (
        <aside className="hidden xl:block sticky top-[72px]">
          <NewPosting characters={postCharacters} catalog={catalog} onChange={onChange} compact />
        </aside>
      )}

      <LfgPlayerCard posting={open} catalog={catalog} onClose={() => setOpen(null)} />
    </div>
  );
}

function FilterSelect({ label, value, onChange, options }: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  options: { value: string; label: string }[];
}) {
  return (
    <label className="flex flex-col gap-1 min-w-0">
      <span className="lfg-filter-label">{label}</span>
      <Select.Root value={value} onValueChange={onChange}>
        <Select.Trigger className="lfg-filter-trigger" aria-label={label} />
        <Select.Content position="popper">
          {options.map((o) => <Select.Item key={o.value} value={o.value}>{o.label}</Select.Item>)}
        </Select.Content>
      </Select.Root>
    </label>
  );
}

function EmptyBoard({ filtered, onClear }: { filtered: boolean; onClear: () => void }) {
  let hint = "Be the first: post your character under My LFG.";
  if (filtered) {
    hint = "Try fewer filters, or post your own character under My LFG.";
  }
  return (
    <div className="lfg-empty">
      <Text as="p" size="3" weight="medium">No players match</Text>
      <Text as="p" size="2" color="gray" mt="1">{hint}</Text>
      {filtered && <Button mt="3" variant="soft" onClick={onClear}>Clear filters</Button>}
    </div>
  );
}
