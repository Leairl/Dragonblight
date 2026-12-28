import React, { useEffect, useState } from 'react';
import { Skeleton } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import "./featured-stream.css";

const FeaturedStream: React.FC = () => {
    const [streamList, setStreamList] = useState<Dragonblight.Stream[]>([]);
    const [selectedStream, setSelectedStream] = useState<string>("");
    const [loading, setLoading] = useState<boolean>(true);

    useEffect(() => {
        let ignore = false;

        const fetchData = async () => {
            const client = new Dragonblight.TwitchClient();
            // the client gives null for an empty response
            const res = (await client.getWowTwitchStreams()) ?? [];
            if (ignore) {
                return;
            }
            const streams = res
                .filter((stream) => stream.userName)
                .sort((a, b) => b.viewerCount - a.viewerCount);
            setStreamList(streams);
            setSelectedStream(streams[0]?.userName ?? "");
        }

        fetchData()
            .catch(console.error)
            .finally(() => {
                if (!ignore) {
                    setLoading(false);
                }
            });

        return () => {
            ignore = true;
        };
    }, []);

    const selected = streamList.find((stream) => stream.userName === selectedStream);

    return (
        <section aria-labelledby="stream-heading" aria-busy={loading}>
            <div className="stream-header">
                <h2 id="stream-heading" className="stream-heading">Featured Stream</h2>
                <a href="https://twitch.tv" className="stream-twitch-link">
                    <span className="stream-dot" aria-hidden="true"></span>
                    Live on Twitch
                </a>
            </div>

            {!loading && !selected && <div className="db-card stream-empty" role="status">No live streams</div>}

            {(loading || selected) && <div className="stream-column">
                <div className="db-card stream-player-card">
                    <div className="stream-player">
                        {!selected && <Skeleton className="stream-frame" />}
                        {selected && <iframe
                            key={selectedStream}
                            title={`${selectedStream} on Twitch`}
                            src={`https://player.twitch.tv/?channel=${selectedStream}&parent=${window.location.hostname}&autoplay=true&muted=true&width=100%`}
                            allowFullScreen={true}
                            width="100%"
                            className="stream-frame">
                        </iframe>}
                    </div>
                    <div className="stream-caption">
                        {!selected && <Skeleton className="stream-caption-skeleton" />}
                        {selected && <>
                            <span className="stream-caption-name">{selected.userName}</span>
                            <span className="stream-caption-title" title={selected.title}>{selected.title}</span>
                        </>}
                    </div>
                </div>

                <div className="db-card">
                    <ul className="stream-list" aria-label="Streamers">
                        {loading && Array.from({ length: 10 }, (_, index) => (
                            <li key={index}><Skeleton className="stream-button-skeleton" /></li>
                        ))}
                        {streamList.map((streamer) => (
                            <li key={streamer.id ?? streamer.userName}>
                                <button
                                    type="button"
                                    className="stream-button"
                                    aria-pressed={streamer.userName === selectedStream}
                                    onClick={() => setSelectedStream(streamer.userName ?? "")}>
                                    <span className="stream-button-name" title={streamer.userName}>{streamer.userName}</span>
                                    <span className="stream-button-viewers">
                                        <span className="stream-dot" aria-hidden="true"></span>
                                        {streamer.viewerCount.toLocaleString()}
                                        <span className="sr-only"> viewers</span>
                                    </span>
                                </button>
                            </li>
                        ))}
                    </ul>
                </div>
            </div>}
        </section>
    );
}

export default FeaturedStream;
