# Using SPADE from several threads

SPADE's objects follow the usual .NET rule: build on one thread, then share. Once an instance has been parsed and frozen, any number of threads can read it at the same time.

## Safe to share

- **A `StringParser`, if you use what `parse()` returns.** One `StringParser` per definition string can be shared by every thread: the definition is read and checked once, when the parser is made, and each `parse()` call works on its own and returns its own `ParsedInstance`. `Definition` is safe too; every thread gets the same object. Only the parser's indexer and its `map` field, kept for older code, hold "the last parse", which threads overwrite, so read parts from the returned `ParsedInstance` instead.
- **A frozen `UtilCollection`.** Hashing, `Equals`, `Contains`, `Count`, indexing, enumerating and `ToString` are all safe from several threads at once. A frozen collection can't change, and its hash is computed once and published safely.
- **Sets as lookup tables.** Everything inside a set is frozen as soon as it goes in, so a shared `HashSet<UtilCollection>` can't be changed under another thread (as long as no thread adds to the set itself).

## Not safe to share

- **A `StringParser`'s indexer and `map` while threads parse.** They hold whichever parse finished last.
- **A collection that is still being built.** Don't call `Add`, or assign to an index, while another thread reads the collection. The same is true of `List` and `HashSet`.

## Recommended pattern

Parse once, freeze the result, then hand it to the workers:

```c#
StringParser parser = new("{((N,E),K) | N is set, E subset N unorderedcross N, K is int}");
ParsedInstance parsed = parser.parse(instance);

UtilCollection nodes = parsed["N"].Freeze();
UtilCollection edges = parsed["E"].Freeze();

Dictionary<string, int> degree = new();
Parallel.ForEach(nodes.ToList(), node =>
{
    // Every thread reads the same frozen collections.
    int d = edges.ToList().Count(edge => edge.Contains(node));
    lock (degree) degree[node.ToString()] = d;
});
```

`Freeze()` freezes a collection and everything inside it, and returns the same collection. After that, any attempt to change it throws `InvalidOperationException`, so a stray `Add` in a worker fails loudly instead of corrupting shared data. `IsFrozen()` tells you whether a collection is frozen.
