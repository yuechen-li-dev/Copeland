// MutableMap and MutableSet are local construction storage; freeze() gives read-only Map and Set.
function tally(words: string[]): Map<string, int> {
  const counts: MutableMap<string, int> = MutableMap<string, int>();
  for (const word of words) {
    counts.set(word, (counts.get(word) ?? 0) + 1);
  }
  return counts.freeze();
}

function distinct(values: int[]): int {
  const seen: MutableSet<int> = MutableSet<int>();
  for (const value of values) {
    seen.add(value);
  }
  return seen.size;
}

function firstKey(counts: Map<string, int>): string {
  const keys: string[] = counts.keys();
  if (keys.length == 0) {
    return "";
  }
  return keys[0];
}
