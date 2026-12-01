using Jolt.Evaluation;
using Jolt.Expressions;
using Jolt.Extensions;
using Jolt.Structure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Jolt.Library.StandardLibrary
{
    internal sealed class QueryMethods : EnumerableWithLambda
    {
        public QueryMethods(IEnumerable<IJsonToken> sequence, LambdaMethod lambda) 
            : base(sequence, lambda)
        {
        }

        public QueryMethods(LambdaMethod lambda)
            : base(Enumerable.Empty<IJsonToken>(), lambda)
        {
        }

        public QueryMethods(IEnumerable<IJsonToken> sequence)
            : base(sequence, null)
        {
        }

        public IEnumerable<IJsonToken> Select(EvaluationContext context)
        {
            return Project(context);
        }

        public IEnumerable<IJsonToken> Where(EvaluationContext context)
        {
            return ProjectWhere(context);
        }

        public IJsonToken Any(EvaluationContext context)
        {
            var isAny = Lambda switch
            {
                null => Sequence.Any(),
                _ => Where(context).Any()
            };
            
            return context.CreateTokenFrom(isAny);
        }

        /// <summary>
        /// Gets whether every element matches the lambda, stopping at the first that doesn't. An empty sequence gives true.
        /// </summary>
        public IJsonToken All(EvaluationContext context)
        {
            return context.CreateTokenFrom(Sequence.All(x => Matches(x, context)));
        }

        /// <summary>
        /// Gets how many elements match the lambda.
        /// </summary>
        public IJsonToken Count(EvaluationContext context)
        {
            return context.CreateTokenFrom(Where(context).LongCount());
        }

        /// <summary>
        /// Gets the first element, or the first that matches the lambda when there is one, stopping there. Null when there's none.
        /// </summary>
        public IJsonToken? First(EvaluationContext context)
        {
            return Lambda is null ? Sequence.FirstOrDefault() : Sequence.FirstOrDefault(x => Matches(x, context));
        }

        /// <summary>
        /// Gets the last element, or the last that matches the lambda when there is one. The elements are tested from the
        /// end, stopping at the first that matches. Null when there's none.
        /// </summary>
        public IJsonToken? Last(EvaluationContext context)
        {
            return Lambda is null ? Sequence.LastOrDefault() : Sequence.Reverse().FirstOrDefault(x => Matches(x, context));
        }

        /// <summary>
        /// Gets the index of the first element that matches the lambda, stopping there, or -1 when none does.
        /// </summary>
        public IJsonToken IndexOf(EvaluationContext context)
        {
            var index = 0L;

            foreach (var item in Sequence)
            {
                if (Matches(item, context))
                {
                    return context.CreateTokenFrom(index);
                }

                index++;
            }

            return context.CreateTokenFrom(-1L);
        }

        public IEnumerable<IJsonToken> Zip(IJsonArray secondSequence, EvaluationContext context)
        {
            return ProjectZip(secondSequence, context);
        }

        public IEnumerable<IJsonToken> Distinct(EvaluationContext context)
        {
            // Keys are compared by their JSON values, as #contains and the set methods compare elements (e.g. 1 and 1.0
            // are the same key, as are objects with the same properties in any order).

            return ProjectByUniqueKey(new HashSet<IJsonToken>(JsonContentComparer.Instance), context);
        }

        public IJsonToken ExecuteLambda(IJsonToken parameterValue, EvaluationContext context)
        {
            var result = ExecuteLambdaWith(parameterValue, context, (body, ctx) => QueryResult<IJsonToken>.Some(ExecuteLambdaBody(body, ctx)));

            return result.Result;
        }

        public IJsonToken ExecuteLambda(IJsonToken parameterValue, IJsonToken secondParameterValue, EvaluationContext context)
        {
            var result = ExecuteLambdaWith(parameterValue, secondParameterValue, context, (body, ctx) =>
            {
                return QueryResult<IJsonToken>.Some(ExecuteLambdaBody(body, ctx));
            });

            return result.Result;
        }

        public new IEnumerable<IJsonToken> TakeWhile(EvaluationContext context)
        {
            return base.TakeWhile(context);
        }

        public new IEnumerable<IJsonToken> Take(EvaluationContext context, int count)
        {
            return base.Take(context, count);
        }

        public new IEnumerable<IJsonToken> SkipWhile(EvaluationContext context)
        {
            return base.SkipWhile(context);
        }

        public new IEnumerable<IJsonToken> Skip(EvaluationContext context, long count)
        {
            return base.Skip(context, count);
        }
    }
}
