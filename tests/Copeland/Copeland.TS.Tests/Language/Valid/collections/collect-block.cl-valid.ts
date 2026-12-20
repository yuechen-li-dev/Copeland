// collect builds a fresh array from the values its body yields, in one loop.
function evensSquared(values: int[]): int[] {
  return collect (const value of values) {
    if (value % 2 == 0) {
      yield value * value;
    }
  };
}

function pairs(values: int[]): int[] {
  const result: int[] = collect (const value of values) {
    yield value;
    yield value * 10;
  };
  return result;
}
