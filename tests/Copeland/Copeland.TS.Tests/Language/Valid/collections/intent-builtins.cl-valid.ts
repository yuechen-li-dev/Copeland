// Intent builtins name the result; the lambda body reads locals without capture.
record Order { customer: string; cents: int; paid: boolean; }

function paidTotal(orders: Order[], minimum: int): int {
  return Sum(orders, order => if (order.paid && order.cents >= minimum) { order.cents } else { 0 });
}

function biggest(orders: Order[], count: int): Order[] {
  return Top(orders, count, order => order.cents);
}

function perCustomer(orders: Order[]): Map<string, int> {
  return Tally(orders, order => order.customer);
}
