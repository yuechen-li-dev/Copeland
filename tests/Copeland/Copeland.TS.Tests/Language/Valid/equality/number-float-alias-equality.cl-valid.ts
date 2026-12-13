// 'number' is a transparent alias of 'float': they compare without conversion.
function isOdd(value: number): boolean {
  return value % 2.0 == 1.0;
}

function same(left: number, right: float): boolean {
  return left == right;
}

function differs(left: float, right: number): boolean {
  return left != right;
}
