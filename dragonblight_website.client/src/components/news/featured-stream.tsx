import React, { useEffect, useRef, useState } from 'react';
import { Skeleton } from "@radix-ui/themes";
import { Link } from "react-router";
import { ChevronLeftIcon, ChevronRightIcon, StarFilledIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import "./featured-stream.css";

const LIST_SIZE = 10;
// how long the top streamers wait for the supporters before they show without them
const SUPPORTER_WAIT_MS = 1500;
// how far a finger has to travel sideways to change the stream
const SWIPE_DISTANCE = 40;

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

// every live supporter first, then the top streamers. The one that is playing never drops off the list.
const buildStreamList = (top: Dragonblight.Stream[], supporters: Dragonblight.Stream[], playing?: Dragonblight.Stream): Dragonblight.Stream[] => {
    const others = top.filter((stream) => !includesStream(supporters, stream));
    const list = [...supporters, ...others].slice(0, LIST_SIZE);
    if (playing && !includesStream(list, playing)) {
        return [...list.slice(0, LIST_SIZE - 1), playing];
    }
    return list;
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
    // where the row under the streams leads; none for a supporter whose channel is already in
    const [invite, setInvite] = useState<"/support" | "/account" | "">("");
    const touchStart = useRef<{ x: number; y: number } | null>(null);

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

    useEffect(() => {
        let ignore = false;
        new Dragonblight.SupporterClient().me()
            .then((status) => {
                if (ignore) {
                    return;
                }
                if (!status?.isSupporter) {
                    setInvite("/support");
                }
                else if (!status.twitchLogin) {
                    setInvite("/account");
                }
            })
            .catch(() => {
                if (!ignore) {
                    setInvite("/support");
                }
            });
        return () => {
            ignore = true;
        };
    }, []);

    // the badge needs more room than the star to be recognizable
    const getStarSize = (label: string): number => {
        if (label === "Supporter") {
            return 16;
        }
        return 11;
    }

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

    const getStarIcon = (label: string, size: number) => {
        if (label === "Supporter") {
            return <img className="stream-supporter-icon" src="/Badges/supporter.png" width={size} height={size} alt="" />;
        }
        return <StarFilledIcon width={size} height={size} aria-hidden />;
    }

    const streamList = buildStreamList(topStreams, supporters, selected);
    const canStep = streamList.length > 1;

    // the next (1) or previous (-1) stream in the list, going around at the ends
    const step = (direction: number) => {
        if (!canStep) {
            return;
        }
        const index = streamList.findIndex((stream) => getLogin(stream) === getLogin(selected));
        setSelected(streamList[(index + direction + streamList.length) % streamList.length]);
    }

    const onTouchStart = (event: React.TouchEvent) => {
        touchStart.current = null;
        if (event.touches.length === 1) {
            touchStart.current = { x: event.touches[0].clientX, y: event.touches[0].clientY };
        }
    }

    const onTouchEnd = (event: React.TouchEvent) => {
        const start = touchStart.current;
        touchStart.current = null;
        if (!start) {
            return;
        }
        const x = event.changedTouches[0].clientX - start.x;
        const y = event.changedTouches[0].clientY - start.y;
        if (Math.abs(x) < SWIPE_DISTANCE || Math.abs(x) < Math.abs(y)) {
            return;
        }
        if (x < 0) {
            step(1);
        }
        else {
            step(-1);
        }
    }

    // drawn twice: outside the card beside the video, and in the caption where the page has no room out there
    const getArrow = (direction: number, className: string) => {
        if (direction < 0) {
            return <button type="button" className={className} aria-label="Previous stream" onClick={() => step(-1)}>
                <ChevronLeftIcon width={22} height={22} aria-hidden />
            </button>;
        }
        return <button type="button" className={className} aria-label="Next stream" onClick={() => step(1)}>
            <ChevronRightIcon width={22} height={22} aria-hidden />
        </button>;
    }

    const getInvite = () => {
        if (invite === "") {
            return null;
        }
        return <Link to={invite} className="stream-invite">
            <img src="/Badges/supporter.png" width={24} height={24} alt="" />
            <span className="stream-invite-text">
                <span className="stream-invite-title">Your stream here</span>
                {invite === "/support" && <span>Supporters from $3 a month</span>}
                {invite === "/account" && <span>Add your Twitch</span>}
            </span>
            <ChevronRightIcon width={18} height={18} aria-hidden />
        </Link>;
    }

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
                    <span className="stream-badge-star">{getStarIcon(selectedLabel, 22)}</span>
                    {selectedLabel}
                </span>}
            </div>

            {!loading && !selected && <div className="db-card">
                <div className="stream-empty" role="status">No live streams</div>
                {getInvite()}
            </div>}

            {(loading || selected) && <div className="db-card stream-card">
                <div className="stream-player">
                    {canStep && <>
                        {getArrow(-1, "stream-arrow side previous")}
                        {getArrow(1, "stream-arrow side next")}
                    </>}
                    {!selected && <Skeleton className="stream-frame" />}
                    {selected && <iframe
                        key={getLogin(selected)}
                        title={`${getName(selected)} on Twitch`}
                        src={getPlayerUrl(selected)}
                        allowFullScreen={true}
                        className="stream-frame">
                    </iframe>}
                </div>
                <div
                    className="stream-caption"
                    onTouchStart={onTouchStart}
                    onTouchEnd={onTouchEnd}
                    onTouchCancel={() => { touchStart.current = null; }}>
                    {canStep && getArrow(-1, "stream-arrow")}
                    <div className="stream-caption-text">
                        {!selected && <Skeleton className="stream-caption-skeleton" />}
                        {selected && <>
                            <span className="stream-caption-name" aria-live="polite">{getName(selected)}</span>
                            <span className="stream-caption-title" title={selected.title}>{selected.title}</span>
                        </>}
                    </div>
                    {canStep && getArrow(1, "stream-arrow")}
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
                                            {getStarIcon(starLabel, getStarSize(starLabel))}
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
                {!loading && getInvite()}
            </div>}
        </section>
    );
}

export default FeaturedStream;
