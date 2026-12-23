// One lookup per observer, neighbor and class. The CPU still enforces
// visibility, priority and byte budgets after the route table comes back.
@compute @numthreads(64, 1, 1)
function Main(@builtin(dispatchThreadId) thread: uint3,
    @binding(0) readonly world: StorageBuffer<u32>,
    @binding(1) readonly tables: StorageBuffer<u32>,
    @binding(2) readwrite output: StorageBuffer<u32>): void {
    let index = thread.x;
    let players = tables[0];
    if (index >= players * 18) { return; }
    let observer = index / 18;
    let cell = world[observer];
    let neighbor = cell + tables[3 + index % 9] - 65;
    output[index] = 0;
    if (neighbor >= 4096 || cell % 64 + 1 < neighbor % 64 || neighbor % 64 + 1 < cell % 64) {
        return;
    }

    var bucket: u32 = neighbor;
    var first: u32 = 0;
    var size: u32 = players;
    if (index % 18 >= 9) {
        bucket = bucket + 4096;
        first = players;
        size = tables[1] - players;
    }
    let count = world[players + bucket];
    if (count == 0) { return; }
    let hash = tables[12 + observer];
    if (count <= 16) {
        output[index] = hash % count;
        return;
    }

    let anchor = first + hash % size;
    let start = players + 16384 + world[players + 8192 + bucket];
    var low: u32 = 0;
    var high: u32 = count;
    // At most one million entities in the lab. Twenty halvings suffice.
    for (let step of BoundedIndices<20>(tables[2])) {
        if (low < high) {
            let middle = (low + high) / 2;
            if (world[start + middle] < anchor) {
                low = middle + 1;
            } else {
                high = middle;
            }
        }
    }
    if (low < count) { output[index] = low; }
}
