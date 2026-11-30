using System.Collections.Generic;

namespace Jolt.Evaluation
{
    /// <summary>
    /// Where a token is written in a transformer, which stays the same when the token is copied (e.g. a loop's template
    /// for each item) or its property is renamed (by an evaluated property name), unlike its current path.
    /// </summary>
    internal sealed class EvaluationOrigin
    {
        public const string RootTransformerName = "Root";

        private readonly EvaluationOrigin? _parent;
        private readonly object? _segment;
        private IReadOnlyList<object>? _segments;

        private EvaluationOrigin(string transformerName, EvaluationOrigin? parent, object? segment)
        {
            TransformerName = transformerName;
            _parent = parent;
            _segment = segment;
        }

        public string TransformerName { get; }

        /// <summary>
        /// Gets the origin of a transformer's root.
        /// </summary>
        public static EvaluationOrigin RootOf(string transformerName) => new EvaluationOrigin(transformerName, default, default);

        public EvaluationOrigin Property(string name) => new EvaluationOrigin(TransformerName, this, name);

        public EvaluationOrigin Element(int index) => new EvaluationOrigin(TransformerName, this, index);

        /// <summary>
        /// Gets the property names and array indexes from the transformer's root, which are worked out when first needed.
        /// </summary>
        public IReadOnlyList<object> Segments
        {
            get
            {
                if (_segments is null)
                {
                    var segments = new List<object>();

                    for (var current = this; current?._segment != null; current = current._parent)
                    {
                        segments.Add(current._segment);
                    }

                    segments.Reverse();
                    _segments = segments;
                }

                return _segments;
            }
        }
    }
}
