import { Link } from "react-router";

// Shown for any address no route matches, on every flavor. It sits inside the page frame,
// so the nav bar, search and footer are still there.
function NotFound() {
  return (
    <div className="flex min-h-[40vh] flex-col items-center gap-3 px-4 pt-10 text-center">
      <h1 className="font-display text-2xl font-semibold text-[color:var(--db-text)]">Page not found</h1>
      <Link to="/" className="text-sm text-[color:var(--db-text-secondary)] underline underline-offset-4 transition-colors hover:text-[color:var(--db-text)]">
        Home
      </Link>
    </div>
  );
}

export default NotFound;
