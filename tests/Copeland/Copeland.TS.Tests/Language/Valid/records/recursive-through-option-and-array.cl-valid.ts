// A record may reach itself through Option or an array: None and [] end the recursion.
record TreeNode {
    left: Option<TreeNode>;
    right: Option<TreeNode>;
}

record Folder {
    name: string;
    children: Folder[];
}

function leaf(): TreeNode {
    return { left: None, right: None };
}

function size(folder: Folder): int {
    let total: int = 1;
    for (const child of folder.children) {
        total = total + size(child);
    }
    return total;
}
