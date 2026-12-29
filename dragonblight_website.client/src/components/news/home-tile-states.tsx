import { Skeleton } from "@radix-ui/themes";

// Placeholder cards, as many and as large as the real ones
export function HomeTileSkeletons() {
    return <div className="home-tiles" role="status" aria-label="Loading">
        {Array.from({ length: 8 }, (_, tile) => <div className="home-tile db-card" key={tile} aria-hidden="true">
            <Skeleton className="home-tile-image" />
            <div className="home-tile-body">
                <div className="home-tile-meta">
                    <Skeleton width="130px" height="12px" />
                    <Skeleton width="110px" height="12px" />
                </div>
                <div className="home-tile-title"><Skeleton width="70%" height="14px" /></div>
                <div className="home-tile-text"><Skeleton width="90%" height="30px" /></div>
            </div>
        </div>)}
    </div>;
}

export function HomeTileError({ text, retry }: { text: string; retry: () => void }) {
    return <div className="home-section-status db-card" role="alert">
        {text} <button className="ml-2 cursor-pointer rounded-md border border-(--gray-a7) bg-(--gray-a3) px-2.5 py-1 text-(--db-text)" onClick={retry}>Retry</button>
    </div>;
}
