namespace HotPotato.Website.Content;

internal sealed record HeroExample(
	string FileName,
	string Source,
	string Function,
	string Arguments,
	string Expected,
	bool UsePageTimestamp = false)
{
	public static IReadOnlyList<HeroExample> All { get; } =
	[
		new(
			"Ownership.hp",
			"""
			void Add(borrow mutable List<u32> values) {
			    values.Add(42);
			}

			public u32 Answer() {
			    var values = new List<u32>();
			    Add(values);
			    return values[0];
			}
			""",
			"Answer",
			"",
			"42"),
		new(
			"Time.hp",
			"""
			import Core.Time;

			public Result<u16, CalendarError> Year(u64 timestamp) {
			    var date = try FromUnixMilliseconds(timestamp);
			    return Ok(date.Year);
			}
			""",
			"Year",
			"1798761600000",
			"Ok(2027)",
			UsePageTimestamp: true),
	];

	public string Invocation => $"{Function}({Arguments})";
}
