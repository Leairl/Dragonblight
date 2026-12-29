import React, { useEffect, useState } from 'react';
import { Skeleton } from "@radix-ui/themes";
import { StarFilledIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import "./featured-stream.css";

const LIST_SIZE = 10;
// how long the top streamers wait for the supporters before they show without them
const SUPPORTER_WAIT_MS = 1500;

// Twitch's own id for a channel. The display name can be non-Latin, so it can't be used for that.
const getLogin = (stream?: Dragonblight.Stream): string => {
    return (stream?.userLogin || stream?.userName || "").toLowerCase();
}

const getName = (stream: Dragonblight.Stream): string => {
    return stream.userName || stream.userLogin || "";
}

const sortStreams = (streams: Dragonblight.Stream[] | null): Dragonblight.Stream[] => {
    // the client gives null for an empty response
    return (streams ?? [])
        .filter((stream) => getLogin(stream))
        .sort((a, b) => b.viewerCount - a.viewerCount);
}

const includesStream = (streams: Dragonblight.Stream[], stream: Dragonblight.Stream): boolean => {
    return streams.some((other) => getLogin(other) === getLogin(stream));
}

// the top streamers, with any supporter who isn't among them in front and the smallest ones making room
const buildStreamList = (top: Dragonblight.Stream[], allSupporters: Dragonblight.Stream[]): Dragonblight.Stream[] => {
    const supporters = allSupporters.slice(0, LIST_SIZE);
    const topTen = top.slice(0, LIST_SIZE);
    const added = supporters.filter((stream) => !includesStream(topTen, stream));
    const others = topTen
        .filter((stream) => !includesStream(supporters, stream))
        .slice(0, LIST_SIZE - supporters.length);
    const kept = topTen.filter((stream) => includesStream(supporters, stream) || includesStream(others, stream));
    return [...added, ...kept];
}

const getPlayerUrl = (stream: Dragonblight.Stream): string => {
    const params = new URLSearchParams({
        channel: getLogin(stream),
        parent: window.location.hostname,
        autoplay: "true",
        muted: "true",
    });
    return `https://player.twitch.tv/?${params}`;
}

const FeaturedStream: React.FC = () => {
    const [topStreams, setTopStreams] = useState<Dragonblight.Stream[]>([]);
    const [supporters, setSupporters] = useState<Dragonblight.Stream[]>([]);
    const [selected, setSelected] = useState<Dragonblight.Stream | undefined>();
    const [loading, setLoading] = useState<boolean>(true);

    useEffect(() => {
        let ignore = false;

        const loadTop = async () => {
            try {
                return sortStreams(await new Dragonblight.TwitchClient().getWowTwitchStreams());
            } catch (error) {
                console.error(error);
                return [];
            }
        }

        const loadSupporters = async () => {
            try {
                return sortStreams(await new Dragonblight.TwitchClient().getSupporterStreams());
            } catch (error) {
                console.error(error);
                return [];
            }
        }

        const fetchData = async () => {
            const supporterRequest = loadSupporters();
            const top = await loadTop();
            if (top.length > 0) {
                const timeout = new Promise<Dragonblight.Stream[]>((resolve) => {
                    window.setTimeout(() => resolve([]), SUPPORTER_WAIT_MS);
                });
                const inTime = await Promise.race([supporterRequest, timeout]);
                if (ignore) {
                    return;
                }
                setTopStreams(top);
                setSupporters(inTime);
                setSelected(inTime[0] ?? top[0]);
                setLoading(false);
            }

            // supporters who came too late join the list, but the video that is playing stays
            const live = await supporterRequest;
            if (ignore) {
                return;
            }
            setSupporters(live);
            if (top.length === 0) {
                setSelected(live[0]);
                setLoading(false);
            }
        }

        fetchData();

        return () => {
            ignore = true;
        };
    }, []);

    // supporter wins when a stream is both
    const getStarLabel = (stream?: Dragonblight.Stream): string => {
        if (!stream) {
            return "";
        }
        if (includesStream(supporters, stream)) {
            return "Supporter";
        }
        if (getLogin(stream) === getLogin(topStreams[0])) {
            return "Top Streamer";
        }
        return "";
    }

    const streamList = buildStreamList(topStreams, supporters);
    const selectedLabel = getStarLabel(selected);

    return (
        <section className="stream-section" aria-labelledby="stream-heading" aria-busy={loading}>
            <h2 id="stream-heading" className="sr-only">Featured Stream</h2>
            <div className="stream-header">
                <a href="https://twitch.tv" className="stream-twitch-link">
                    <span className="stream-dot" aria-hidden="true"></span>
                    Live on Twitch
                </a>
                {selectedLabel && <span className="stream-badge">
                    <StarFilledIcon className="stream-badge-star" aria-hidden />
                    {selectedLabel}
                </span>}
            </div>

            {!loading && !selected && <div className="db-card stream-empty" role="status">No live streams</div>}

            {(loading || selected) && <div className="db-card stream-card">
                <div className="stream-player">
                    {!selected && <Skeleton className="stream-frame" />}
                    {selected && <iframe
                        key={getLogin(selected)}
                        title={`${getName(selected)} on Twitch`}
                        src={getPlayerUrl(selected)}
                        allowFullScreen={true}
                        className="stream-frame">
                    </iframe>}
                </div>
                <div className="stream-caption">
                    {!selected && <Skeleton className="stream-caption-skeleton" />}
                    {selected && <>
                        <span className="stream-caption-name">{getName(selected)}</span>
                        <span className="stream-caption-title" title={selected.title}>{selected.title}</span>
                    </>}
                </div>

                <ul className="stream-list" aria-label="Streamers">
                    {loading && Array.from({ length: LIST_SIZE }, (_, index) => (
                        <li key={index}><Skeleton className="stream-button-skeleton" /></li>
                    ))}
                    {streamList.map((streamer) => {
                        const starLabel = getStarLabel(streamer);
                        return (
                            <li key={getLogin(streamer)}>
                                <button
                                    type="button"
                                    className="stream-button"
                                    aria-pressed={getLogin(streamer) === getLogin(selected)}
                                    onClick={() => setSelected(streamer)}>
                                    <span className="stream-button-heading">
                                        <span className="stream-button-name" title={getName(streamer)}>{getName(streamer)}</span>
                                        {starLabel && <span className="stream-button-star" title={starLabel}>
                                            <StarFilledIcon width={11} height={11} aria-hidden />
                                            <span className="sr-only"> {starLabel}</span>
                                        </span>}
                                    </span>
                                    <span className="stream-button-viewers">
                                        <span className="stream-dot" aria-hidden="true"></span>
                                        {streamer.viewerCount.toLocaleString()}
                                        <span className="sr-only"> viewers</span>
                                    </span>
                                </button>
                            </li>
                        );
                    })}
                </ul>
            </div>}
        </section>
    );
}

export default FeaturedStream;
