namespace HotPotato.Bytecode;

public enum Opcode : byte
{
	PushConstant = 1,
	LoadLocal = 2,
	StoreLocal = 3,
	Convert = 4,
	Binary = 5,
	Call = 6,
	Jump = 7,
	BranchFalse = 8,
	Return = 9,
	ReturnVoid = 10,
	LoadField = 11,
	StoreField = 12,
	DescribeComponent = 13,
	EntryPoint = 14,
	DebugCallable = 15,
	ReleaseEntryPoint = 16,
	NonBlocking = 17,
	TimerDeadline = 18,
	CopyPacked = 19,
	Initialize = 20,
	BindCallback = 21,
}
