import { useState } from "react";
import { HomeTileError, HomeTileSkeletons } from "./home-tile-states";
import { useNewsData } from "./use-news-data";
import "../home-page/home-section.css";

interface NewsPost {
    id: string | number; title: string; url: string; image: string; category: string; excerpt: string; createdAt: string;
}
const date = (value: string) => new Date(value).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });

// the site's background artwork, for posts without a picture and pictures that fail to load
const defaultImage = "/Background/background.webp";
function NewsImage({ url }: { url: string }) {
    const [failedUrl, setFailedUrl] = useState<string>();
    let src = defaultImage;
    if (url && url !== failedUrl) {
        src = url;
    }
    return <img className="home-tile-image" src={src} alt="" width={44} height={44} loading="lazy" onError={() => setFailedUrl(url)} />;
}

export default function WowNews() {
    const { data: posts, error, retry } = useNewsData<NewsPost[]>("/api/news", "WoW news could not be loaded. Please try again.");
    return <section className="home-section" aria-labelledby="wow-news-heading">
        <header className="home-section-header">
            <h2 className="home-section-heading" id="wow-news-heading">WoW News</h2>
        </header>
        <div aria-live="polite">
            {error && <HomeTileError text={error} retry={retry} />}
            {!error && !posts && <HomeTileSkeletons />}
            {posts && posts.length === 0 && <p className="home-section-status db-card">No recent news</p>}
            {posts && posts.length > 0 && <div className="home-tiles">{posts.slice(0, 8).map(post =>
                <a className="home-tile db-card" key={post.id} href={post.url} target="_blank" rel="noopener noreferrer">
                    <NewsImage url={post.image} />
                    <div className="home-tile-body">
                        <div className="home-tile-meta">
                            <span><span className="home-tile-source">Wowhead</span> · {post.category}</span>
                            <time dateTime={post.createdAt}>{date(post.createdAt)}</time>
                        </div>
                        <h3 className="home-tile-title" title={post.title}>{post.title}</h3>
                        <p className="home-tile-text">{post.excerpt}</p>
                    </div>
                </a>)}
            </div>}
        </div>
    </section>;
}
