namespace Jolt.Evaluation
{
    /// <summary>
    /// Receives an observation of each expression that a transformer evaluates, with where it is in the transformer, what
    /// it evaluated to and how long it took, as set with <see cref="JoltOptions.WithEvaluationObserver"/>.
    /// </summary>
    /// <remarks>
    /// Observations are made on the thread that runs the transformation, as each expression finishes, so a part of an
    /// expression (e.g. a method call's argument) is observed before the expression it's part of. An expression that's
    /// evaluated more than once (e.g. within a loop's template or a lambda) is observed each time.
    /// </remarks>
    public interface IEvaluationObserver
    {
        /// <summary>
        /// Called when an expression, or a part of one, has been evaluated or has failed.
        /// </summary>
        /// <param name="observation">What was evaluated, where it is in the transformer, and its result.</param>
        void OnEvaluated(EvaluationObservation observation);
    }
}
