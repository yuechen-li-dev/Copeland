// Leaf ends the recursion, so Node { child: Leaf { value: 1 } } is a finite value.
record Node {
  child: Tree;
}

record Leaf {
  value: number;
}

type Tree = Node | Leaf;
