//how the Stats page writes its numbers

export function formatCount(count: number): string {
  return count.toLocaleString("en-US");
}

export function formatPlayers(count: number): string {
  if (count === 1) {
    return "1 player";
  }
  return formatCount(count) + " players";
}

export function formatShare(count: number, total: number): string {
  if (count === 0 || total === 0) {
    return "0.0%";
  }
  const percent = count / total * 100;
  if (percent < 0.05) {
    return "<0.1%";
  }
  return percent.toFixed(1) + "%";
}
