using Lua;
using Lua.Runtime;

namespace HBHT.Core.Lua;

/// <content>Lua that's kept from one call to the next, as only a menu's is (docs/systems/menus.md#a-menus-lua).</content>
internal sealed partial class LuaSandbox
{
    /// <summary>What a call may spend.</summary>
    private long _budget = LuaLimits.Budget;

    /// <summary>Runs a file's code in a new environment, and gives what its functions are found in: the table it returns, or else that environment.</summary>
    public LuaTable Load(Prototype code)
    {
        Begin(LuaLimits.Budget);
        _names.Clear();
        var environment = NewEnvironment();
        var returned = Call(new LuaClosure(State, code, environment), default, hasArgument: false);
        return returned.TryRead<LuaTable>(out var module) ? module : environment;
    }

    /// <summary>Calls a function of a file's that was loaded, on a budget of its own.</summary>
    public void Call(LuaFunction function, LuaValue argument, long budget)
    {
        Begin(budget);
        Call(function, argument, hasArgument: true);
    }

    /// <summary>How much the last call allocated, in bytes, whether or not it kept it.</summary>
    public long Allocated => GC.GetAllocatedBytesForCurrentThread() - _allocatedAtStart;

    private void Begin(long budget)
    {
        (_used, _budget, _allocatedAtStart) = (0, budget, GC.GetAllocatedBytesForCurrentThread());
        State.SetHook(_hook, "", LuaLimits.Slice);
    }

    private LuaValue Call(LuaFunction function, LuaValue argument, bool hasArgument)
    {
        var top = State.Stack.Count;
        try
        {
            State.Push(function);
            if (hasArgument)
                State.Push(argument);
            var count = Sync(State.CallAsync(top, top));
            return count > 0 ? State.Stack[top] : LuaValue.Nil;
        }
        finally
        {
            if (State.Stack.Count > top)
                State.Stack.PopUntil(top);
            _budget = LuaLimits.Budget;
        }
    }

    /// <summary>
    /// How much is kept in what a file has: the values in every table that can be got to from it, and a value for every <see cref="LuaLimits.CharactersPerInstruction"/> letters of its words. It stops counting at
    /// <paramref name="most"/>.
    /// </summary>
    /// <param name="functions">Those of it that are called, wherever the file has them now.</param>
    public long KeptIn(LuaTable of, IEnumerable<LuaFunction?> functions, long most)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance) { Base, _environmentMeta };
        var next = new Stack<object>();
        long kept = 0;
        Add(of);
        foreach (var function in functions.OfType<LuaFunction>())
            Add(function);
        while (next.Count > 0 && kept < most)
        {
            switch (next.Pop())
            {
                case LuaTable table:
                    foreach (var (key, value) in table)
                    {
                        kept++;
                        Add(key);
                        Add(value);
                    }
                    if (table.Metatable is { } meta)
                        Add(meta);
                    break;
                case LuaClosure closure:
                    foreach (var held in closure.UpValues)
                        Add(held.GetValue());
                    break;
            }
        }
        return Math.Min(kept, most);

        void Add(LuaValue value)
        {
            if (value.TryRead<LuaTable>(out var table))
            {
                if (seen.Add(table))
                    next.Push(table);
            }
            else if (value.TryRead<LuaFunction>(out var function))
            {
                if (function is LuaClosure && seen.Add(function))
                    next.Push(function);
            }
            else if (value.TryRead<string>(out var words) && words.Length >= LuaLimits.CharactersPerInstruction && seen.Add(words))
            {
                kept += words.Length / LuaLimits.CharactersPerInstruction;
            }
        }
    }
}
