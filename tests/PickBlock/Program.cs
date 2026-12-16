using PickBlock;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
var tool = new Token("axe", 1); var stone = new Token("stone", 99); var wood = new Token("wood", 300);
var bag = new List<Token> { tool, new Token("coal", 50), wood };
Check(Transfer.FromBackpack(bag, 0, i => i.Id == "wood"), "Backpack pick failed");
Check(ReferenceEquals(bag[0], wood) && ReferenceEquals(bag[2], tool), "Swap lost original item or stack");
var chest = new List<Token> { stone };
var before = bag.ToArray();
Check(!Transfer.FromChest(bag, 0, chest, i => i.Id == "stone"), "Full inventory must refuse chest pull");
Check(bag.SequenceEqual(before) && ReferenceEquals(chest[0], stone), "Failed transfer mutated inventory");
bag.Add(null);
Check(Transfer.FromChest(bag, 0, chest, i => i.Id == "stone"), "Chest pull failed");
Check(chest[0] == null && ReferenceEquals(bag[0], stone) && ReferenceEquals(bag[3], wood), "Items lost or duplicated");
var emptySlot = new List<Token> { null };
Check(Transfer.FromChest(emptySlot, 0, bag, i => i.Id == "axe"), "Empty selected slot should work without extra space");
Check(ReferenceEquals(emptySlot[0], tool) && bag.Count(i => ReferenceEquals(i, tool)) == 0, "Tool duplicated");
Check(!Transfer.FromChest(bag, 0, bag, i => true), "Self-transfer allowed");
Check(!Transfer.FromBackpack(bag, -1, i => true), "Invalid slot allowed");
Check(!Transfer.FromBackpack(bag, 0, i => i.Id == "absent"), "Missing item spawned");
Console.WriteLine("PASS: stack-preserving swap, full-backpack refusal, displaced-item safety, chest removal, no duplication and invalid/missing-item handling.");
record Token(string Id, int Stack);
