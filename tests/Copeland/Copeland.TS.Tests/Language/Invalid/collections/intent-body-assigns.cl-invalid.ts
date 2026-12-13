function bad(values: int[]): int {
  let seen: int = 0;
  return Count(values, value => (seen = value) > 0);
}
