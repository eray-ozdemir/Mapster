using System;
using System.Collections.Generic;
using Mapster.Utils;

namespace Mapster
{
    public class MapContextScope : IDisposable
    {
        public static MapContextScope Required()
        {
            return new MapContextScope();
        }

        public static MapContextScope RequiresNew()
        {
            return new MapContextScope(true);
        }

        public MapContext Context { get; }

        private readonly MapContext? _previousContext;
        private bool _isCreating;

        public MapContextScope() : this(false) { }
        public MapContextScope(bool ignorePreviousContext)
        {
            _previousContext = MapContext.Current;

            this.Context = ignorePreviousContext
                ? new MapContext()
                : _previousContext ?? new MapContext();

            MapContext.Current = this.Context;
        }

        //Real nesting is rarely deeper, so most mappings only pay for counting
        private const int UncheckedDepth = 50;

        /// <summary>
        /// Call this before an object is created from mapped members. It isn't in the references yet, so a circular reference can't find it.
        /// </summary>
        /// <param name="key">The source and the type of the object</param>
        /// <param name="mapping">Identifies the mapping, because another one can map the same source in a different way</param>
        /// <exception cref="InvalidOperationException">The object needs itself, so the mapping would never end</exception>
        public void BeginCreation(ReferenceTuple key, object mapping)
        {
            _isCreating = true;
            if (++Context.CreationDepth <= UncheckedDepth)
                return;

            //If this mapping is already creating the object, it does the same again, unless the references have changed since then
            Context.Creations ??= new HashSet<(ReferenceTuple, object, int)>();
            if (!Context.Creations.Add((key, mapping, Context.References.Count)))
                throw new InvalidOperationException(
                    $"Cannot map the circular reference to '{key.DestinationType.Name}', because its members are needed to create it. Limit it with MaxDepth"
                    + (CanBeMappedAsClass(key.DestinationType) ? ", or add [AdaptWith(AdaptDirectives.DestinationAsClass)] to the record." : "."));
        }

        private static bool CanBeMappedAsClass(Type type)
        {
            return RecordTypeIdentityHelper.IsRecordType(type)
                && !RecordTypeIdentityHelper.IsClassDirectiveTarget(type)
                && type.GetConstructor(Type.EmptyTypes) != null;
        }

        public void Dispose()
        {
            if (_isCreating)
            {
                _isCreating = false;
                if (--Context.CreationDepth == 0)
                    Context.Creations = null;
            }
            MapContext.Current = _previousContext;
        }

        public static TResult GetOrAddMapReference<TResult>(ReferenceTuple key, Func<ReferenceTuple, TResult> mapFn) where TResult : notnull
        {
            using var context = new MapContextScope();
            var dict = context.Context.References;
            if (!dict.TryGetValue(key, out var reference))
                dict[key] = reference = mapFn(key);
            return (TResult)reference;
        }
    }
}
