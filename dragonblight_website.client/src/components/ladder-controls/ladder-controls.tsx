import { FC, ReactNode } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { Button, Callout, SegmentedControl, Skeleton, Table } from "@radix-ui/themes";
import { Cross2Icon, InfoCircledIcon } from "@radix-ui/react-icons";
import { Pagination } from "react-headless-pagination";
import { ClassColor } from "../../helpers/classColorHelper";
import { specIcon } from "../../helpers/classIconHelper";
import "./ladder-controls.css";

//The controls the rankings and activity tables have in common.

interface RegionToggleProps {
  defaultValue?: string;
  //the region showing, for a page whose region can change without a click here
  value?: string;
  disabled: boolean;
  onSelect: (region: string) => void;
}

//what a region slider shows for each region
export const RegionFlag: FC<{ region: "us" | "eu" }> = (props) => (
  <img src={`/Regions/${props.region}.svg`} alt={props.region.toUpperCase()} className="region-flag" />
);

export const RegionToggle: FC<RegionToggleProps> = (props) => {
  let wrapperClass = "";
  if (props.disabled) {
    wrapperClass = "div-disabled";
  }
  return (
    <div className={wrapperClass}>
      <SegmentedControl.Root className="slider-border w-[100px] grow-0" defaultValue={props.defaultValue} value={props.value}>
        <SegmentedControl.Item onClick={() => props.onSelect("us")} value="us">
          <RegionFlag region="us" />
        </SegmentedControl.Item>
        <SegmentedControl.Item onClick={() => props.onSelect("eu")} value="eu">
          <RegionFlag region="eu" />
        </SegmentedControl.Item>
      </SegmentedControl.Root>
    </div>
  );
};

//the site is always dark, whatever the visitor's system is set to
const paginationStyles = {
  compact: {
    arrowButton: "bg-[#292c31] mx-1 h-[28px] w-[28px] py-2 px-2.5 inline-flex justify-center items-center gap-x-1.5 text-xs first:rounded-s-lg last:rounded-e-lg border border-black disabled:opacity-50 disabled:pointer-events-none text-white hover:bg-white/10 ",
    inactivePage: "bg-transparent h-[28px] w-[28px] flex justify-center items-center text-center first:rounded-s-md last:rounded-e-md py-3 px-4 text-xs focus:outline-hidden disabled:opacity-50 disabled:pointer-events-none text-white hover:bg-white/10 focus:bg-white/10",
    activePage: "h-[28px] w-[28px] flex justify-center items-center text-center first:rounded-s-md last:rounded-e-md py-3 px-4 text-xs focus:outline-hidden disabled:opacity-50 disabled:pointer-events-none bg-neutral-600 text-white focus:bg-neutral-500",
    page: "mx-px",
    truncableText: " ... ",
  },
  large: {
    arrowButton: "bg-[#292c31] mx-2 min-h-[38px] min-w-[38px] py-2 px-2.5 inline-flex justify-center items-center gap-x-1.5 text-sm first:rounded-s-lg last:rounded-e-lg border border-black disabled:opacity-50 disabled:pointer-events-none text-white hover:bg-white/10 ",
    inactivePage: "bg-[#292c31] min-h-[38px] min-w-[38px] flex justify-center items-center py-2 px-3 text-sm first:rounded-s-lg last:rounded-e-lg focus:outline-hidden disabled:opacity-50 disabled:pointer-events-none text-white hover:bg-white/10 focus:bg-white/10",
    activePage: " min-h-[38px] min-w-[38px] flex justify-center items-center py-2 px-3 text-sm first:rounded-s-lg last:rounded-e-lg focus:outline-hidden disabled:opacity-50 disabled:pointer-events-none bg-neutral-600 text-white focus:bg-neutral-500",
    page: "mx-1",
    truncableText: " - ",
  },
};

const PageArrow: FC<{ path: string }> = (props) => (
  <svg
    className="shrink-0 size-3.5"
    xmlns="http://www.w3.org/2000/svg"
    width="24"
    height="24"
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    strokeWidth="2"
    strokeLinecap="round"
    strokeLinejoin="round"
  >
    <path d={props.path}></path>
  </svg>
);

interface LadderPaginationProps {
  page: number;
  onPageChange: (page: number) => void;
  size: keyof typeof paginationStyles;
  className: string;
  navClassName: string;
  //shows which characters are on this page, next to the buttons
  showCount?: boolean;
  //how many pages there are. Ladders always offer 100; a guild roster has as many as it fills
  totalPages?: number;
  //how many entries a page has, 50 unless given
  perPage?: number;
  //how many entries there are in all, which caps the count on the last page and is shown after it
  totalItems?: number;
  //how many entries are on this page, for a list whose length isn't known. With none there is no count
  shownItems?: number;
  //what the count calls the entries, "Characters" unless given
  itemLabel?: string;
}

export const LadderPagination: FC<LadderPaginationProps> = (props) => {
  const styles = paginationStyles[props.size];
  let totalPages = 100;
  if (props.totalPages !== undefined) {
    totalPages = props.totalPages;
  }
  let itemLabel = "Characters";
  if (props.itemLabel !== undefined) {
    itemLabel = props.itemLabel;
  }
  let perPage = 50;
  if (props.perPage !== undefined) {
    perPage = props.perPage;
  }
  const firstShown = props.page * perPage + 1;
  let lastShown = (props.page + 1) * perPage;
  let ofTotal = "";
  if (props.totalItems !== undefined) {
    lastShown = Math.min(lastShown, props.totalItems);
    ofTotal = ` of ${props.totalItems.toLocaleString()}`;
  }
  if (props.shownItems !== undefined) {
    lastShown = props.page * perPage + props.shownItems;
  }
  const showCount = props.showCount && props.shownItems !== 0;
  return (
    <Pagination
      currentPage={props.page}
      totalPages={totalPages}
      edgePageCount={1}
      middlePagesSiblingCount={1}
      setCurrentPage={props.onPageChange}
      className={props.className}
      truncableText={styles.truncableText}
      truncableClassName=""
    >
      <nav className={props.navClassName}>
        {showCount && (
          <span className="font-bold flex flex-1 text-sm items-center">
            Showing {firstShown} - {lastShown}{ofTotal} {itemLabel}
          </span>
        )}
        <ul className="flex items-center">
          <Pagination.PrevButton className={styles.arrowButton} aria-label="Previous page">
            <PageArrow path="m15 18-6-6 6-6" />
          </Pagination.PrevButton>
          <Pagination.PageButton
            inactiveClassName={styles.inactivePage}
            activeClassName={styles.activePage}
            className={styles.page}
          />
          <Pagination.NextButton className={styles.arrowButton} aria-label="Next page">
            <PageArrow path="m9 18 6-6-6-6" />
          </Pagination.NextButton>
        </ul>
      </nav>
    </Pagination>
  );
};

//takes the rows' place under a ladder's header when there are none
export const LadderNotice: FC<{ text: string }> = (props) => (
  <Callout.Root color="red">
    <Callout.Icon>
      <InfoCircledIcon />
    </Callout.Icon>
    <Callout.Text>{props.text}</Callout.Text>
  </Callout.Root>
);

//placeholder rows while a ladder page loads. desktopColumns: how many of the table's columns phones don't show, past the first three
export const LadderSkeletonRows: FC<{ desktopColumns?: number }> = ({ desktopColumns = 3 }) => (
  <>
    {[0, 1, 2].map((row) => (
      <Table.Row key={"skeleton" + row}>
        <Table.Cell>
          <Skeleton></Skeleton>
        </Table.Cell>
        <Table.Cell>
          <Skeleton></Skeleton>
        </Table.Cell>
        <Table.Cell>
          <Skeleton></Skeleton>
        </Table.Cell>
        {/* only three columns show on mobile */}
        {Array.from({ length: desktopColumns }, (_, cell) => (
          <Table.Cell key={cell} className="desktopOnly">
            <Skeleton></Skeleton>
          </Table.Cell>
        ))}
      </Table.Row>
    ))}
  </>
);

interface MobileDetailsDialogProps {
  characterName: string | undefined;
  className: string | undefined;
  specName: string | undefined;
  children: ReactNode; // a MobileDetailRow for each of the row's hidden columns
}

//the "View" button and popup a ladder row uses on mobile, where its columns are hidden
export const MobileDetailsDialog: FC<MobileDetailsDialogProps> = (props) => (
  <Dialog.Root>
    <Dialog.Trigger asChild>
      <Button className="z-10 mobile-view-button" variant="outline">
        View
      </Button>
    </Dialog.Trigger>
    <Dialog.Portal>
      <Dialog.Overlay className="backdrop-blur-sm data-[state=open]:animate-overlayShow fixed inset-0" />
      <Dialog.Content className="mobile-details-dialog data-[state=open]:animate-contentShow fixed top-[50%] left-[50%] w-[90vw] max-w-[420px] max-h-[85vh] overflow-x-hidden overflow-y-auto translate-x-[-50%] translate-y-[-50%] focus:outline-hidden">
        <header className="mobile-details-head">
          <img
            src={specIcon(props.className, props.specName)}
            alt=""
            onError={(e) => {
              if (!e.currentTarget.src.endsWith("/unknown.png")) {
                e.currentTarget.src = "/unknown.png";
              }
            }}
          />
          <div>
            <Dialog.Title style={{ color: ClassColor.get(props.className ?? "") }}>{props.characterName}</Dialog.Title>
            <Dialog.Description>{props.specName} {props.className}</Dialog.Description>
          </div>
          <Dialog.Close asChild>
            <button type="button" className="mobile-details-close" aria-label="Close"><Cross2Icon width={18} height={18} /></button>
          </Dialog.Close>
        </header>
        {props.children}
      </Dialog.Content>
    </Dialog.Portal>
  </Dialog.Root>
);

interface MobileDetailRowProps {
  label: string;
  valueClassName?: string;
  children: ReactNode;
}

export const MobileDetailRow: FC<MobileDetailRowProps> = (props) => {
  let valueClass = "mobile-details-value";
  if (props.valueClassName) {
    valueClass += " " + props.valueClassName;
  }
  return (
    <div className="mobile-details-row">
      <span className="mobile-details-label">{props.label}</span>
      <span className={valueClass}>{props.children}</span>
    </div>
  );
};
