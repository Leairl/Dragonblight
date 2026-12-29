import "./hidden-page.css";

interface HiddenLabelProps {
  text: string;
}

/** Stands under the name, where the guild is on other profiles. */
function HiddenLabel({ text }: HiddenLabelProps) {
  return (
    <span className="hidden-label" role="status">
      <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <path d="M9.9 5.2A10 10 0 0 1 12 5c5.5 0 9 5 9.8 7a14 14 0 0 1-2.6 3.7M6.5 6.7A14.5 14.5 0 0 0 2.2 12c.8 2 4.3 7 9.8 7a9.6 9.6 0 0 0 5.3-1.6M9.9 9.9a3 3 0 0 0 4.2 4.2M3.5 3.5l17 17" />
      </svg>
      {text}
    </span>
  );
}

export default HiddenLabel;
