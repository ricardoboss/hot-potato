using System.Diagnostics.CodeAnalysis;
using System.Text;
using HotPotato.Bytecode;
using HotPotato.Compiler;
using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class RuntimeCapabilitiesTests
{
	[Test]
	public void AcceptsCompatibleImageAndRejectsOtherFormats()
	{
		var current = RuntimeCapabilities.Decode(Payload("test", [2], 1, 32768));
		Assert.DoesNotThrow(() => current.ValidateImage([72, 80, 66, 67, 2, 0, 0, 0]));
		Assert.That(() => current.ValidateImage([72, 80, 66, 67, 1, 0, 0, 0]),
			Throws.TypeOf<IOException>().With.Message.Contains("Bytecode format 1"));
		var old = RuntimeCapabilities.Decode(Payload("test", [1], 1, 32768));
		Assert.That(() => old.ValidateImage([72, 80, 66, 67, 2, 0, 0, 0]),
			Throws.TypeOf<IOException>().With.Message.Contains("Bytecode format 2"));
	}

	[Test]
	public void AcceptsAdvertisedFormatsInsteadOfComparingProductVersions()
	{
		var capabilities = RuntimeCapabilities.Decode(Payload("0.3.0", [1, 2], 1, 16));
		Assert.That(capabilities.ProductVersion, Is.EqualTo("0.3.0"));
		Assert.That(capabilities.PatchVersions, Is.EqualTo(new byte[] { 1, }));
		Assert.That(capabilities.MaxImageBytes, Is.EqualTo(16));
		Assert.DoesNotThrow(() => capabilities.ValidateImage([72, 80, 66, 67, 2, 0, 0, 0]));
		Assert.That(() => capabilities.ValidateImage([72, 80, 66, 67, 1, 0, 0, 0]),
			Throws.TypeOf<IOException>().With.Message.Contains("Rebuild"));
		Assert.That(() => capabilities.ValidateImage([72, 80, 66, 67, 9, 0, 0, 0]), Throws.TypeOf<IOException>());
	}

	[Test]
	public void RejectsUnstructuredOrIncompleteCapabilities()
	{
		Assert.That(() =>
				RuntimeCapabilities.Decode([.. "Hot Potato test; bytecode v1; patch v1; max image 32768 bytes"u8]),
			Throws.TypeOf<IOException>());

		var valid = Payload("test", [2], 1, 32768);
		for (var length = 0; length < valid.Length; length++)
			// ReSharper disable once AccessToModifiedClosure
			Assert.That(() => RuntimeCapabilities.Decode(valid[..length]), Throws.TypeOf<IOException>());

		Assert.That(() => RuntimeCapabilities.Decode([.. valid, 0]), Throws.TypeOf<IOException>());
		Assert.That(() => RuntimeCapabilities.Decode(Payload("test", [], 1, 32768)), Throws.TypeOf<IOException>());
		Assert.That(() => RuntimeCapabilities.Decode(Payload("test", [2], 0, 32768)), Throws.TypeOf<IOException>());
	}

	[Test]
	public void IgnoresUnknownFieldsAndAllowsMissingOptionalFeatures()
	{
		var old = RuntimeCapabilities.Decode(Payload("older", [2], null, 32768));
		Assert.That(old.PatchVersions, Is.Empty);
		Assert.That(old.OptionalCommands, Is.Empty);

		var restart = RuntimeCapabilities.Decode([.. Payload("newer", [2], 1, 32768), 9, 1, 0, 5]);
		Assert.That(restart.OptionalCommands,
			Is.EqualTo(new byte[]
			{
				5
			}));

		var newer = RuntimeCapabilities.Decode([.. Payload("newer", [1, 2], 1, 32768), 42, 3, 0, 7, 8, 9]);
		Assert.That(newer.BytecodeVersions,
			Is.EqualTo(new ushort[]
			{
				1, 2,
			}));
		Assert.That(newer.PatchVersions,
			Is.EqualTo(new byte[]
			{
				1,
			}));
	}

	[Test]
	public void DecodesResourceLimitsAndRejectsDuplicateOrMissingEntries()
	{
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(older.ResourceLimits, Is.Empty);

		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write(Payload("test", [2], 1, 32768));
		writer.Write((byte)11);
		writer.Write((ushort)65);

		foreach (var limit in Enum.GetValues<ApplicationResourceLimit>())
		{
			writer.Write((byte)limit);
			writer.Write((uint)limit * 10);
		}

		var payload = stream.ToArray();
		var decoded = RuntimeCapabilities.Decode(payload);
		Assert.That(decoded.ResourceLimits.Count, Is.EqualTo(13));
		Assert.That(decoded.ResourceLimits[ApplicationResourceLimit.ObjectBytes], Is.EqualTo(90));
		var invalid = (byte[])payload.Clone();
		invalid[^5] = 12;
		Assert.That(() => RuntimeCapabilities.Decode(invalid), Throws.TypeOf<IOException>());
		invalid[^5] = 255;
		Assert.That(() => RuntimeCapabilities.Decode(invalid), Throws.TypeOf<IOException>());
	}

	[Test]
	public void ValidatesApplicationLimitFeaturesAndDeviceCeilings()
	{
		byte[] image = [.. "HPBC"u8, 2, 0, 0, 0, 0, 0, .. "LIMT"u8, 1, 5, 2, 0, 0, 0];
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("application resource limits"));

		var capable = older with
		{
			BytecodeFeatures = [10],
			ResourceLimits = new Dictionary<ApplicationResourceLimit, uint>
			{
				[ApplicationResourceLimit.Timers] = 2,
			},
		};
		Assert.DoesNotThrow(() => capable.ValidateImage(image));
		image[^4] = 3;
		Assert.That(() => capable.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("exceeds device maximum 2"));
	}


	[Test]
	public void RequiresStructuredDebugResultFeature()
	{
		byte[] image =
		[
			.. "HPBC"u8, 2, 0, 1, 0,
			1, 0, 70, 6, 0, 0, 1, 0, 6, 1, 0, 0, 0, 9,
			0, 0, .. "FAIL"u8, .. "DBGR"u8, 1, 0, 0, 0, 4, 0, 0, 0, 1, 0, 6, 0,
		];
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768)) with
		{
			BytecodeFeatures = [11],
		};
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("structured debug results"));

		var capable = older with
		{
			BytecodeFeatures = [11, 15],
		};
		Assert.DoesNotThrow(() => capable.ValidateImage(image));
		Assert.That(() => capable.ValidateImage(image[..^1]), Throws.TypeOf<IOException>());
	}

	[Test]
	public void RequiresReloadLayoutFeature()
	{
		byte[] image = [.. "HPBC"u8, 2, 0, 0, 0, 1, 0, 1, 0, 67, .. new byte[32], 0, 0, 0, 0,
			.. "LAYO"u8, .. new byte[32],];
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("reload layout metadata"));

		var capable = older with
		{
			BytecodeFeatures = [16],
		};
		Assert.DoesNotThrow(() => capable.ValidateImage(image));
		Assert.That(() => capable.ValidateImage(image[..^1]), Throws.TypeOf<IOException>());
	}

	[Test]
	public void RequiresConfigurationUpdatesFeature()
	{
		byte[] image = [.. "HPBC"u8, 2, 0, 0, 0, 0, 0, .. "CDUP"u8,];
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("configuration updates"));

		var capable = older with
		{
			BytecodeFeatures = [17],
		};
		Assert.DoesNotThrow(() => capable.ValidateImage(image));
	}

	[Test]
	public void RequiresIndexedInlineStorageFeature()
	{
		var result = new CompilerService().Compile("public u8 At(u32 index) { u8[2] values = [1, 2]; return values[index]; }");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var image = BytecodeEmitter.Emit(result.Program!, debug: false).Bytes;
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("indexed inline storage"));

		Assert.DoesNotThrow(() => (older with { BytecodeFeatures = [19], }).ValidateImage(image));
	}

	[Test]
	public void ArrayDebugResultsRequireTheIndexedStorageCapability()
	{
		var result = new CompilerService().Compile("public u8[2] Values() { return [1, 2]; }");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var image = BytecodeEmitter.Emit(result.Program!).Bytes;
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768)) with { BytecodeFeatures = [15], };
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("indexed inline storage"));

		Assert.DoesNotThrow(() => (older with { BytecodeFeatures = [15, 19], }).ValidateImage(image));
	}

	[Test]
	public void RequiresBitwiseOperationsFeature()
	{
		var result = new CompilerService().Compile("public u8 Shift(u8 value, u32 count) { return value << count; }");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		var image = BytecodeEmitter.Emit(result.Program!, debug: false).Bytes;
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("bitwise operations"));

		Assert.DoesNotThrow(() => (older with { BytecodeFeatures = [18], }).ValidateImage(image));
	}

	[Test]
	public void RequiresInitializationFailureCallbackFeature()
	{
		byte[] image = [.. "HPBC"u8, 2, 0, 0, 0, 0, 0, .. "FAIL"u8];
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("initialization failure callbacks"));

		var capable = older with
		{
			BytecodeFeatures = [11]
		};
		Assert.DoesNotThrow(() => capable.ValidateImage(image));
	}

	[Test]
	public void RequiresAdvertisedOwnedListFeatureBeforeTransfer()
	{
		byte[] image = [72, 80, 66, 67, 2, 0, 1, 0, 1, 0, 70, 15, 0, 0, 1, 0, 15, 1, 0, 0, 0, 9];
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("owned lists"));
		var newer = RuntimeCapabilities.Decode([.. Payload("newer", [2], 1, 32768), 10, 1, 0, 1]);
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[Test]
	public void RequiresOwnedEnumHandleCapabilityBeforeTransfer()
	{
		byte[] image = [72, 80, 66, 67, 2, 0, 1, 0, 1, 0, 70, 16, 0, 0, 1, 0, 16, 1, 0, 0, 0, 9];
		var older = RuntimeCapabilities.Decode([.. Payload("older", [2], 1, 32768), 10, 5, 0, 1, 2, 3, 4, 5]);
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("owned enum handles"));
		var newer = RuntimeCapabilities.Decode([.. Payload("newer", [2], 1, 32768), 10, 6, 0, 1, 2, 3, 4, 5, 6]);
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[TestCase((byte)PrimitiveType.StringHandle)]
	[TestCase((byte)PrimitiveType.OptionalStringHandle)]
	public void RequiresStringCapabilityBeforeTransfer(byte type)
	{
		byte[] image = [72, 80, 66, 67, 2, 0, 1, 0, 1, 0, 70, type, 0, 0, 1, 0, type, 1, 0, 0, 0, 9];
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("owned strings"));
		var newer = older with
		{
			BytecodeFeatures = [12],
		};
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[Test]
	public void RequiresNativeJobCapabilityBeforeTransfer()
	{
		byte[] image = [.. "HPBC"u8, 2, 0, 0, 0, 0, 0, .. "JOBS"u8];
		var older = RuntimeCapabilities.Decode([.. Payload("older", [2], 1, 32768), 10, 7, 0, 1, 2, 3, 4, 5, 6, 7]);
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("native job submission"));
		var newer = RuntimeCapabilities.Decode([.. Payload("newer", [2], 1, 32768), 10, 8, 0, 1, 2, 3, 4, 5, 6, 7, 8]);
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[Test]
	public void RequiresOwnedJobCapabilityBeforeTransfer()
	{
		byte[] image = [.. "HPBC"u8, 2, 0, 0, 0, 0, 0, .. "JOB2"u8];
		var older = RuntimeCapabilities.Decode([.. Payload("older", [2], 1, 32768), 10, 8, 0, 1, 2, 3, 4, 5, 6, 7, 8]);
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("owned native job payloads"));
		var newer = RuntimeCapabilities.Decode(
			[.. Payload("newer", [2], 1, 32768), 10, 9, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[Test]
	public void RequiresAbsoluteJobCapabilityBeforeTransfer()
	{
		byte[] image = [.. "HPBC"u8, 2, 0, 0, 0, 0, 0, .. "JOBS"u8, .. "JUTC"u8];
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768)) with
		{
			BytecodeFeatures = [8],
		};
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("absolute UTC job scheduling"));
		Assert.DoesNotThrow(() => (older with { BytecodeFeatures = [8, 14] }).ValidateImage(image));
	}

	[Test]
	public void RequiresConfiguredComponentCapabilityBeforeTransfer()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write("HPBC"u8);
		writer.Write((ushort)2);
		writer.Write((ushort)0);
		writer.Write((ushort)1);
		writer.Write((ushort)1);
		writer.Write("C"u8);
		writer.Write(new byte[32]);
		writer.Write((ushort)0);
		writer.Write((ushort)0);
		writer.Write("CONF"u8);
		writer.Write((ushort)1);
		writer.Write((byte)8);
		var image = stream.ToArray();
		var older = RuntimeCapabilities.Decode(Payload("older", [2], 1, 32768));
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("configured components"));
		var newer = RuntimeCapabilities.Decode([.. Payload("newer", [2], 1, 32768), 10, 2, 0, 1, 2]);
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[Test]
	public void RequiresTypedKeyCapabilityBeforeTransfer()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write("HPBC"u8);
		writer.Write((ushort)2);
		writer.Write((ushort)0);
		writer.Write((ushort)1);
		writer.Write((ushort)1);
		writer.Write("C"u8);
		writer.Write(new byte[32]);
		writer.Write((ushort)0);
		writer.Write((ushort)0);
		writer.Write("CONF"u8);
		writer.Write((ushort)0);
		writer.Write("KEYS"u8);
		writer.Write((ushort)1);
		writer.Write((ushort)1);
		writer.Write("K"u8);
		writer.Write((ushort)1);
		writer.Write((byte)8);
		var image = stream.ToArray();
		var older = RuntimeCapabilities.Decode([.. Payload("older", [2], 1, 32768), 10, 2, 0, 1, 2]);
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("typed component keys"));
		var newer = RuntimeCapabilities.Decode([.. Payload("newer", [2], 1, 32768), 10, 3, 0, 1, 2, 3]);
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[TestCase(false)]
	[TestCase(true)]
	public void RequiresEventCapabilityAfterKeyMetadata(bool chained)
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write("HPBC"u8);
		writer.Write((ushort)2);
		writer.Write((ushort)0);
		writer.Write((ushort)1);
		writer.Write((ushort)1);
		writer.Write("C"u8);
		writer.Write(new byte[32]);
		writer.Write((ushort)0);
		writer.Write((ushort)0);
		writer.Write("KEYS"u8);
		writer.Write((ushort)1);
		writer.Write((ushort)1);
		writer.Write("K"u8);
		writer.Write((ushort)1);
		writer.Write((byte)8);
		writer.Write(chained ? "EVN2"u8 : "EVNT"u8);
		writer.Write((ushort)1);
		writer.Write((byte)0);
		writer.Write((ushort)1);
		writer.Write((byte)8);
		var image = stream.ToArray();
		var older = RuntimeCapabilities.Decode([.. Payload("older", [2], 1, 32768), 10, 3, 0, 1, 2, 3]);
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("component events"));
		var single = RuntimeCapabilities.Decode([.. Payload("single", [2], 1, 32768), 10, 4, 0, 1, 2, 3, 4]);
		if (chained)
			Assert.That(() => single.ValidateImage(image),
				Throws.TypeOf<IOException>().With.Message.Contains("chained event connections"));
		else
			Assert.DoesNotThrow(() => single.ValidateImage(image));

		var newer = RuntimeCapabilities.Decode([.. Payload("newer", [2], 1, 32768), 10, 5, 0, 1, 2, 3, 4, 5]);
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[Test]
	public void RequiresOwnedEventCapabilityAfterOwnedEnumSupport()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write("HPBC"u8);
		writer.Write((ushort)2);
		writer.Write((ushort)0);
		writer.Write((ushort)1);
		writer.Write((ushort)1);
		writer.Write("C"u8);
		writer.Write(new byte[32]);
		writer.Write((ushort)0);
		writer.Write((ushort)0);
		writer.Write("EVN3"u8);
		writer.Write((ushort)1);
		writer.Write((byte)0);
		writer.Write((ushort)1);
		writer.Write((byte)15);
		var image = stream.ToArray();
		var older = RuntimeCapabilities.Decode([.. Payload("older", [2], 1, 32768), 10, 6, 0, 1, 2, 3, 4, 5, 6]);
		Assert.That(() => older.ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("owned event payloads"));
		var newer = RuntimeCapabilities.Decode([.. Payload("newer", [2], 1, 32768), 10, 7, 0, 1, 2, 3, 4, 5, 6, 7]);
		Assert.DoesNotThrow(() => newer.ValidateImage(image));
	}

	[Test]
	public void RejectsAbsentOrIncompatibleNativeSignatureBeforeTransfer()
	{
		var name = Encoding.UTF8.GetBytes("Core.Bits.LeadingZeroCount");
		using var imageStream = new MemoryStream();
		using var imageWriter = new BinaryWriter(imageStream);
		imageWriter.Write("HPBC"u8);
		imageWriter.Write((ushort)2);
		imageWriter.Write((ushort)1);
		imageWriter.Write((ushort)name.Length);
		imageWriter.Write(name);
		imageWriter.Write((byte)8);
		imageWriter.Write((ushort)1);
		imageWriter.Write((ushort)1);
		imageWriter.Write((byte)8);
		imageWriter.Write(2u);
		imageWriter.Write((byte)0);
		imageWriter.Write((byte)5);
		imageWriter.Write((ushort)0);
		var image = imageStream.ToArray();

		var basePayload = Payload("test", [2], 1, 32768);
		Assert.That(() => RuntimeCapabilities.Decode(basePayload).ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("Core.Bits.LeadingZeroCount"));
		using var signatureStream = new MemoryStream();
		using var signatureWriter = new BinaryWriter(signatureStream);
		signatureWriter.Write((ushort)name.Length);
		signatureWriter.Write(name);
		signatureWriter.Write((byte)8);
		signatureWriter.Write((ushort)1);
		signatureWriter.Write((byte)8);
		signatureWriter.Write((byte)5);
		var signature = signatureStream.ToArray();
		var capabilities = (byte[])
		[
			.. basePayload, 5, (byte)(signature.Length + 2), 0, (byte)signature.Length, 0, .. signature
		];
		Assert.DoesNotThrow(() => RuntimeCapabilities.Decode(capabilities).ValidateImage(image));
		capabilities[^1] = 9;
		Assert.That(() => RuntimeCapabilities.Decode(capabilities).ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("incompatible"));
		Assert.That(() => RuntimeCapabilities.Decode(capabilities[..^1]), Throws.TypeOf<IOException>());
	}

	[Test]
	public void ReadsMultiWordReturnLayoutsBeforeEntryPoint()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write("HPBC"u8);
		writer.Write((ushort)2);
		writer.Write((ushort)2);
		writer.Write((ushort)1);
		writer.Write("F"u8);
		writer.Write(byte.MaxValue);
		writer.Write((ushort)2);
		writer.Write((byte)6);
		writer.Write((byte)8);
		writer.Write((ushort)0);
		writer.Write((ushort)0);
		writer.Write(1u);
		writer.Write((byte)9);
		writer.Write((ushort)1);
		writer.Write("S"u8);
		writer.Write((byte)10);
		writer.Write((ushort)0);
		writer.Write((ushort)0);
		writer.Write(1u);
		writer.Write((byte)14);
		writer.Write((ushort)0);
		var capabilities = RuntimeCapabilities.Decode(Payload("test", [2], 1, 32768));
		Assert.That(capabilities.ValidateImage(stream.ToArray()), Is.EqualTo(ImageDeploymentMode.Debug));
	}

	[Test]
	public void NegotiatesNativeValueBindingsAndRejectsChangedOwnershipBeforeTransfer()
	{
		var list = (byte)PrimitiveType.ListHandle;
		byte[] image =
		[
			.. "HPBC"u8, 2, 0, 1, 0,
			1, 0, (byte)'F', (byte)PrimitiveType.U32,
			1, 0, 1, 0, list,
			4, 0, 0, 0, 0, 0, 2, 2,
			0, 0,
		];
		byte[] signature = [1, 0, (byte)'F', (byte)PrimitiveType.U32, 1, 0, list, 0, 0, 2];
		var payload = Payload("test", [2], 1, 32768);
		byte[] older = [.. payload, 10, 1, 0, 1];
		byte[] newer =
		[
			.. payload,
			10, 2, 0, 1, 13,
			12, (byte)(signature.Length + 2), 0, (byte)signature.Length, 0, .. signature,
		];
		Assert.That(() => RuntimeCapabilities.Decode(older).ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("native value bindings"));
		Assert.DoesNotThrow(() => RuntimeCapabilities.Decode(newer).ValidateImage(image));

		// A v1 runtime still reports the old mask. Decode its capabilities so negotiation can reject v2 clearly.
		byte[] previousSignature = [.. signature];
		previousSignature[^3] = 8;
		byte[] previous = [.. Payload("previous", [1], 1, 32768),
			12, (byte)(previousSignature.Length + 2), 0, (byte)previousSignature.Length, 0, .. previousSignature];
		Assert.That(() => RuntimeCapabilities.Decode(previous).ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("Bytecode format 2"));

		newer[^1] = 3;
		Assert.That(() => RuntimeCapabilities.Decode(newer).ValidateImage(image),
			Throws.TypeOf<IOException>().With.Message.Contains("incompatible"));
		newer[^1] = 0;
		Assert.That(() => RuntimeCapabilities.Decode(newer), Throws.TypeOf<IOException>());
	}

	[Test]
	[SuppressMessage("ReSharper", "AccessToDisposedClosure")]
	public void NegotiatesContextualMultiWordNativeSignature()
	{
		var name = Encoding.UTF8.GetBytes("Core.Timers.Timer.Create");
		using var imageStream = new MemoryStream();
		using var image = new BinaryWriter(imageStream);
		image.Write("HPBC"u8);
		image.Write((ushort)2);
		image.Write((ushort)1);
		image.Write((ushort)name.Length);
		image.Write(name);
		image.Write(byte.MaxValue);
		image.Write((ushort)2);
		image.Write((byte)6);
		image.Write((byte)9);
		image.Write((ushort)1);
		image.Write((ushort)1);
		image.Write((byte)1);
		image.Write(3u);
		image.Write((byte)0);
		image.Write((byte)0);
		image.Write((byte)1);
		image.Write((ushort)0);

		using var signatureStream = new MemoryStream();
		using var signature = new BinaryWriter(signatureStream);
		signature.Write((ushort)name.Length);
		signature.Write(name);
		signature.Write(byte.MaxValue);
		signature.Write((ushort)2);
		signature.Write((byte)6);
		signature.Write((byte)9);
		signature.Write((ushort)1);
		signature.Write((byte)1);
		signature.Write((byte)0);
		signature.Write((byte)1);

		var record = signatureStream.ToArray();
		var payload = Payload("test", [2], 1, 32768);
		byte[] extended = [.. payload, 6, (byte)(record.Length + 2), 0, (byte)record.Length, 0, .. record];
		Assert.DoesNotThrow(() => RuntimeCapabilities.Decode(extended).ValidateImage(imageStream.ToArray()));
		Assert.That(() => RuntimeCapabilities.Decode(payload).ValidateImage(imageStream.ToArray()),
			Throws.TypeOf<IOException>().With.Message.Contains("missing or incompatible"));
		extended[^1] = 0;
		Assert.That(() => RuntimeCapabilities.Decode(extended).ValidateImage(imageStream.ToArray()),
			Throws.TypeOf<IOException>().With.Message.Contains("missing or incompatible"));
	}

	[Test]
	public void DecodesBootDiagnosticsFromPing()
	{
		var diagnostics = RuntimeCapabilities.Decode(
				[.. Payload("test", [2], 1, 32768), 7, 1, 0, 9, 8, 4, 0, 0, 32, 0, 0])
			.BootDiagnostics;
		Assert.That(diagnostics.ResetCause, Is.EqualTo(DeviceResetCause.Brownout));
		Assert.That(diagnostics.MainStackBytes, Is.EqualTo(8192u));
		Assert.That(diagnostics.Describe(), Does.Contain("brownout"));
	}

	private static byte[] Payload(string product, ushort[] versions, byte? patch, uint max)
	{
		var name = Encoding.UTF8.GetBytes(product);
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)1);
		writer.Write((ushort)name.Length);
		writer.Write(name);
		writer.Write((byte)2);
		writer.Write((ushort)(versions.Length * 2));
		foreach (var version in versions)
			writer.Write(version);

		if (patch is { } patchVersion)
		{
			writer.Write((byte)3);
			writer.Write((ushort)1);
			writer.Write(patchVersion);
		}

		writer.Write((byte)4);
		writer.Write((ushort)4);
		writer.Write(max);

		return stream.ToArray();
	}
}
