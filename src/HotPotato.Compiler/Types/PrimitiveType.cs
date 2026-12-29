namespace HotPotato.Compiler.Types;

public enum PrimitiveType
{
	Void = 0,
	Bool = 1,
	I8 = 2,
	I16 = 3,
	I32 = 4,
	I64 = 5,

	U8 = 6,
	U16 = 7,
	U32 = 8,
	U64 = 9,
	ComponentDescription = 10,
	TimerTick = 11,
	TimerHandle = 12,
	EventHandle = 13,
	TimerCallback = 14,
	ListHandle = 15,
	OptionalListHandle = 16,
	StringHandle = 17,
	OptionalStringHandle = 18,
}
