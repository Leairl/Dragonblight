import { PersonIcon } from "@radix-ui/react-icons";

//the player's profile icon: the character portrait they picked, or a plain person when they haven't
export default function ProfileIcon({ url, size }: { url?: string; size: number }) {
  const style = { width: size, height: size };
  if (url) {
    return <img src={url} alt="" className="rounded-full object-cover flex-none border border-white/15" style={style} />;
  }
  return (
    <span className="rounded-full flex-none inline-flex items-center justify-center bg-white/10 text-white/70" style={style}>
      <PersonIcon width={Math.round(size * 0.6)} height={Math.round(size * 0.6)} aria-hidden />
    </span>
  );
}
