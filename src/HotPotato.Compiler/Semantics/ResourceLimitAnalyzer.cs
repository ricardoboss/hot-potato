using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Semantics;

internal static class ResourceLimitAnalyzer
{
	public static IReadOnlyList<SyntaxDiagnostic> Analyze(IrProgram program)
	{
		List<SyntaxDiagnostic> diagnostics = [];

		foreach (var function in program.Functions.Where(function =>
			         function.ExternalEffects is null &&
			         function.Span.Path?.StartsWith("sdk/", StringComparison.Ordinal) != true))
		{
			Check(
				ApplicationResourceLimit.LocalBytes,
				function.Slots.Sum(slot => (long)slot.Type.StorageWidth()),
				function.Span,
				$"Function '{function.Name}' requires",
				"local bytes");
			Check(
				ApplicationResourceLimit.StackValues,
				Math.Max(function.Parameters.Count, function.ReturnLayout.Count),
				function.Span,
				$"Function '{function.Name}' requires",
				"operand stack slots");

			foreach (var block in function.Blocks)
			{
				foreach (var call in block.Instructions.OfType<IrInstruction.Call>())
					Check(
						ApplicationResourceLimit.StackValues,
						Math.Max(call.Arguments.Count, call.Targets.Count),
						call.Span,
						$"Call to '{call.Function}' requires",
						"operand stack slots");

				IrInstruction.Call[] timers =
				[
					.. block.Instructions.OfType<IrInstruction.Call>()
						.Where(call => call.Function == "Core.Timers.Timer.Create")
				];
				if (timers.Length != 0 &&
				    Limit(ApplicationResourceLimit.Timers) is { } timerLimit &&
				    timers.Length > timerLimit)
					Warn(timers[0].Span,
						timerLimit == 0
							? "Timer creation will be rejected because the application allows no timers."
							: $"Creating {timers.Length} timers may exceed the {timerLimit} timer slots.");

				IrInstruction.ScheduleJob[] jobs = [.. block.Instructions.OfType<IrInstruction.ScheduleJob>()];
				if (jobs.Length != 0 &&
				    Limit(ApplicationResourceLimit.NativeJobs) is { } jobLimit &&
				    jobs.Length > jobLimit)
					Warn(jobs[0].Span,
						jobLimit == 0
							? "Job submission will be rejected because the application allows no native jobs."
							: $"Submitting {jobs.Length} jobs here may exceed the application's {jobLimit} job slots.");

				var reservations = jobs.Sum(job => job.Completions.Count);
				if (reservations != 0 &&
				    Limit(ApplicationResourceLimit.EventHandlers) is { } slots &&
				    reservations > slots)
					Warn(jobs[0].Span,
						$"These jobs may reserve {reservations} completion slots, but only {slots} are available.");

				foreach (var connections in block.Instructions.OfType<IrInstruction.ConnectEvent>()
					         .Where(connection => !connection.IsInitializationFailure)
					         .GroupBy(connection => (connection.Description, connection.Event)))
				{
					var count = connections.Count();
					var first = connections.First();
					if (Limit(ApplicationResourceLimit.EventSubscriptions) is { } subscriptions &&
					    count > subscriptions)
						Warn(first.Span,
							$"Event connects {count} handlers but only {subscriptions} subscriptions are available.");

					if (Limit(ApplicationResourceLimit.EventHandlers) is { } handlers && count > handlers)
						Warn(first.Span,
							$"Event fan-out requires {count} queue slots, but the application allows only {handlers}.");
				}
			}
		}

		return diagnostics;

		uint? Limit(ApplicationResourceLimit limit) =>
			program.ResourceLimits.TryGetValue(limit, out var maximum) ? maximum : null;

		void Check(ApplicationResourceLimit limit, long required, SourceSpan span, string subject, string unit)
		{
			if (Limit(limit) is { } maximum && required > maximum)
				diagnostics.Add(new(
					"HP2013",
					$"{subject} {required} {unit}, exceeding the application's {maximum}.",
					span));
		}

		void Warn(SourceSpan span, string message) =>
			diagnostics.Add(new("HP2014", message, span)
			{
				IsWarning = true
			});
	}
}
