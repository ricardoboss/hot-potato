namespace HotPotato.Compiler.Types;

public enum ApplicationResourceLimit : byte
{
	EventHandlers = 1,
	EventSources = 2,
	EventSubscriptions = 3,
	NativeJobs = 4,
	Timers = 5,
	Components = 6,
	ComponentDepth = 7,
	Objects = 8,
	ObjectBytes = 9,
	Instructions = 10,
	CallDepth = 11,
	StackValues = 12,
	LocalBytes = 13,
}
