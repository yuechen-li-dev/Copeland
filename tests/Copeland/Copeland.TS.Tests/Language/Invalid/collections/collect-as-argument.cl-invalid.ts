function count(values: int[]): int {
  return pairsLength(collect (const value of values) { yield value; });
}

function pairsLength(values: int[]): int {
  return values.length;
}
