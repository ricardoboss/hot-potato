using System.Buffers.Binary;
using System.Text;
using HotPotato.Bytecode;
using HotPotato.Compiler.Types;

namespace HotPotato.Tooling;

public sealed record RuntimeCapabilities(
	string ProductVersion,
	IReadOnlyList<ushort> BytecodeVersions,
	int MaxImageBytes,
	IReadOnlyList<byte> PatchVersions)
{
	private const byte OwnedLists = 1;
	private const byte ConfiguredComponents = 2;
	private const byte TypedComponentKeys = 3;
	private const byte ComponentEvents = 4;
	private const byte ChainedEventConnections = 5;
	private const byte OptionalListHandles = 6;
	private const byte OwnedEventPayloads = 7;
	private const byte NativeJobs = 8;
	private const byte OwnedNativeJobs = 9;
	private const byte ApplicationResourceLimits = 10;
	private const byte InitializationFailureCallbacks = 11;
	private const byte OwnedStrings = 12;
	private const byte NativeValueBindings = 13;
	private const byte AbsoluteUtcJobs = 14;
	private const byte StructuredDebugResults = 15;
	private const byte ReloadLayouts = 16;
	private const byte ConfigurationUpdates = 17;
	private const byte BitwiseOperations = 18;
	private const byte IndexedInlineStorage = 19;

	public IReadOnlyList<NativeBindingSignature> NativeBindings { get; init; } = [];

	public IReadOnlyList<byte> OptionalCommands { get; init; } = [];

	public IReadOnlyList<byte> BytecodeFeatures { get; init; } = [];

	public RuntimeBootDiagnostics BootDiagnostics { get; init; } = new(null, null);

	public IReadOnlyDictionary<ApplicationResourceLimit, uint> ResourceLimits { get; init; } =
		new Dictionary<ApplicationResourceLimit, uint>();

	public static RuntimeCapabilities Decode(byte[] payload)
	{
		try
		{
			var encoding = new UTF8Encoding(false, true);
			using var reader = new BinaryReader(new MemoryStream(payload), encoding);
			string? product = null;
			List<ushort> versions = [];
			byte[] patches = [];
			byte[] optionalCommands = [];
			byte[] bytecodeFeatures = [];
			List<NativeBindingSignature> bindings = [];
			Dictionary<ApplicationResourceLimit, uint> resourceLimits = [];
			var maximum = 0u;
			HashSet<byte> seen = [];

			while (reader.BaseStream.Position < reader.BaseStream.Length)
			{
				var id = reader.ReadByte();
				var length = reader.ReadUInt16();
				var value = reader.ReadBytes(length);

				if (value.Length != length || (id is (>= 1 and <= 6) or 9 or 10 or 11 or 12 && !seen.Add(id)))
					throw InvalidCapabilities();

				switch (id)
				{
					case 1:
						product = encoding.GetString(value);

						break;
					case 2:
						if (length == 0 || length % sizeof(ushort) != 0)
							throw InvalidCapabilities();

						for (var offset = 0; offset < length; offset += sizeof(ushort))
							versions.Add(BinaryPrimitives.ReadUInt16LittleEndian(value.AsSpan(offset)));

						break;
					case 3:
						patches = value;

						break;
					case 4:
						if (length != sizeof(uint))
							throw InvalidCapabilities();

						maximum = BinaryPrimitives.ReadUInt32LittleEndian(value);

						break;
					case 5:
						bindings.AddRange(DecodeBindings(value, encoding, extended: false));

						break;
					case 6:
						bindings.AddRange(DecodeBindings(value, encoding, extended: true));

						break;
					case 9:
						optionalCommands = value;

						break;
					case 10:
						bytecodeFeatures = value;

						break;
					case 11:
						resourceLimits = DecodeResourceLimits(value);

						break;
					case 12:
						bindings.AddRange(DecodeBindings(value, encoding, extended: true, valueBinding: true));

						break;
				}
			}

			if (string.IsNullOrWhiteSpace(product) ||
			    versions.Count == 0 ||
			    versions.Contains(0) ||
			    patches.Contains((byte)0) ||
			    maximum == 0 ||
			    maximum > int.MaxValue ||
			    versions.Contains(BytecodeFormat.Version) && bindings.Any(binding =>
				    binding.ValueAccess is not null && binding.Effects.HasFlag(NativeEffect.MayBlock)))
				throw InvalidCapabilities();

			return new(product, versions, (int)maximum, patches)
			{
				NativeBindings = bindings,
				OptionalCommands = optionalCommands,
				BytecodeFeatures = bytecodeFeatures,
				BootDiagnostics = RuntimeBootDiagnostics.Decode(payload),
				ResourceLimits = resourceLimits,
			};
		}
		catch (Exception exception) when (exception is EndOfStreamException or DecoderFallbackException)
		{
			throw new IOException("The runtime returned invalid capabilities.", exception);
		}
	}

	private static Dictionary<ApplicationResourceLimit, uint> DecodeResourceLimits(ReadOnlySpan<byte> value)
	{
		const int recordSize = 1 + sizeof(uint);

		if (value.Length == 0 || value.Length % recordSize != 0)
			throw InvalidCapabilities();

		Dictionary<ApplicationResourceLimit, uint> result = [];
		HashSet<byte> seen = [];

		for (var offset = 0; offset < value.Length; offset += recordSize)
		{
			var id = value[offset];

			if (id == 0 || !seen.Add(id))
				throw InvalidCapabilities();

			var limit = (ApplicationResourceLimit)id;
			if (Enum.IsDefined(limit))
				result.Add(limit, BinaryPrimitives.ReadUInt32LittleEndian(value[(offset + 1)..]));
		}

		if (result.Count != Enum.GetValues<ApplicationResourceLimit>().Length)
			throw InvalidCapabilities();

		return result;
	}

	private static List<NativeBindingSignature> DecodeBindings(
		byte[] bytes,
		Encoding encoding,
		bool extended,
		bool valueBinding = false)
	{
		using var reader = new BinaryReader(new MemoryStream(bytes), encoding);
		List<NativeBindingSignature> bindings = [];

		while (reader.BaseStream.Position < reader.BaseStream.Length)
		{
			var record = ReadExactly(reader, reader.ReadUInt16());
			using var signature = new BinaryReader(new MemoryStream(record), encoding);
			var name = encoding.GetString(ReadExactly(signature, signature.ReadUInt16()));
			var result = ReadLayout(signature);
			var parameters = ReadExactly(signature, signature.ReadUInt16());
			var effects = (NativeEffect)signature.ReadByte();
			var context = extended ? signature.ReadByte() : (byte)0;

			if (context > 1)
				throw InvalidCapabilities();
			var contextual = context == 1;
			var access = valueBinding ? ReadExactly(signature, parameters.Length) : null;
			if (valueBinding && (contextual || !ValidValueAccess(parameters, result, access!)))
				throw InvalidCapabilities();

			if (name.Length == 0 || signature.BaseStream.Position != signature.BaseStream.Length)
				throw InvalidCapabilities();

			var binding = new NativeBindingSignature(name, result, parameters, effects, contextual, access);

			if (bindings.Any(binding.Matches))
				throw InvalidCapabilities();

			bindings.Add(binding);
		}

		return bindings;
	}

	private static bool ValidValueAccess(byte[] parameters, byte[] result, byte[] access) =>
		parameters.Concat(result).Any(word => ((PrimitiveType)word).IsOwnedHandleSlot()) &&
		parameters.Concat(result).All(word =>
			((PrimitiveType)word).IsInteger() || word == (byte)PrimitiveType.Bool || ((PrimitiveType)word).IsOwnedHandleSlot()) &&
		parameters.Length == access.Length &&
		parameters.Zip(access).All(pair =>
			((PrimitiveType)pair.First).IsOwnedHandleSlot()
				? pair.Second is >= 1 and <= 3 &&
				  !(pair is { Second: 3, First: (byte)PrimitiveType.StringHandle or (byte)PrimitiveType.OptionalStringHandle })
				: pair.Second == 0);

	private static byte[] ReadLayout(BinaryReader reader)
	{
		var type = reader.ReadByte();

		if (type == 0)
			return [];

		if (type != byte.MaxValue)
			return [type];

		var count = reader.ReadUInt16();

		if (count < 2)
			throw new IOException("Invalid return layout.");

		return ReadExactly(reader, count);
	}

	private static byte[] ReadExactly(BinaryReader reader, int length)
	{
		var bytes = reader.ReadBytes(length);

		if (bytes.Length != length)
			throw new EndOfStreamException();

		return bytes;
	}

	private static IOException InvalidCapabilities() => new("The runtime returned invalid capabilities.");

	public ImageDeploymentMode ValidateImage(ReadOnlySpan<byte> image)
	{
		if (image.Length < 6 || !image[..4].SequenceEqual("HPBC"u8))
			throw new IOException("Invalid bytecode image signature.");

		var version = BinaryPrimitives.ReadUInt16LittleEndian(image[4..]);

		if (!BytecodeVersions.Contains(version))
			throw new IOException(
				$"Bytecode format {version} is incompatible with runtime {ProductVersion} " +
				$"(supports {string.Join(", ", BytecodeVersions)}).");

		if (image.Length > MaxImageBytes)
			throw new IOException($"The runtime supports images up to {MaxImageBytes} bytes.");

		if (version != BytecodeFormat.Version)
			throw new IOException($"Bytecode format {version} is not supported by this CLI. Rebuild the application.");

		return ValidateNativeImports(image);
	}

	private ImageDeploymentMode ValidateNativeImports(ReadOnlySpan<byte> image)
	{
		try
		{
			var encoding = new UTF8Encoding(false, true);
			using var reader = new BinaryReader(new MemoryStream(image.ToArray()), encoding);
			reader.BaseStream.Position = 6;
			var count = reader.ReadUInt16();
			var mode = ImageDeploymentMode.Standalone;

			for (var index = 0; index < count; index++)
			{
				var name = encoding.GetString(ReadExactly(reader, reader.ReadUInt16()));
				var result = ReadLayout(reader);

				var parameters = reader.ReadUInt16();
				var slots = ReadExactly(reader, reader.ReadUInt16());

				if (!BytecodeFeatures.Contains(OwnedLists) &&
				    (slots.Contains((byte)PrimitiveType.ListHandle) || result.Contains((byte)PrimitiveType.ListHandle)))
					throw new IOException($"Runtime {ProductVersion} does not support owned lists.");

				if (!BytecodeFeatures.Contains(OptionalListHandles) &&
				    (slots.Contains((byte)PrimitiveType.OptionalListHandle) ||
				     result.Contains((byte)PrimitiveType.OptionalListHandle)))
					throw new IOException($"Runtime {ProductVersion} does not support owned enum handles.");

				if (!BytecodeFeatures.Contains(OwnedStrings) &&
				    (slots.Any(slot =>
					     slot is (byte)PrimitiveType.StringHandle or (byte)PrimitiveType.OptionalStringHandle) ||
				     result.Any(slot =>
					     slot is (byte)PrimitiveType.StringHandle or (byte)PrimitiveType.OptionalStringHandle)))
					throw new IOException($"Runtime {ProductVersion} does not support owned strings.");

				var length = reader.ReadUInt32();

				if (length > reader.BaseStream.Length - reader.BaseStream.Position)
					throw new EndOfStreamException();

				if (length == 0)
					continue;

				var marker = reader.ReadByte();

				if (marker is 14 or 16)
				{
					if (mode != ImageDeploymentMode.Standalone)
						throw new IOException("Multiple application entry points.");

					mode = marker == 14 ? ImageDeploymentMode.Debug : ImageDeploymentMode.Release;
				}

				if (marker != 0)
				{
					reader.BaseStream.Position += length - 1;
					continue;
				}

				if (length < 2)
					throw new IOException("Invalid external function signature.");

				var effects = (NativeEffect)reader.ReadByte();
				var context = length > 2 ? reader.ReadByte() : (byte)0;
				var contextual = context == 1;
				byte[]? access = null;
				if (context == 2)
				{
					if (!BytecodeFeatures.Contains(NativeValueBindings))
						throw new IOException($"Runtime {ProductVersion} does not support native value bindings.");

					if (length != 3 + slots.Length || effects.HasFlag(NativeEffect.MayBlock))
						throw new IOException("Invalid external value signature.");

					access = ReadExactly(reader, slots.Length);
					if (!ValidValueAccess(slots, result, access))
						throw new IOException("Invalid external value access.");
				}
				else if (context > 1 || length != (contextual ? 3 : 2))
					throw new IOException("Invalid external function context.");

				if (parameters != slots.Length)
					throw new IOException("Invalid external function signature.");

				var binding = new NativeBindingSignature(name, result, slots, effects, contextual, access);

				if (!NativeBindings.Any(binding.Matches))
					throw new IOException(
						$"Native binding '{name}' is missing or incompatible on runtime {ProductVersion}.");
			}

			if (reader.BaseStream.Position < reader.BaseStream.Length)
				ValidateComponentFeatures(reader, count);

			return mode;
		}
		catch (Exception exception) when (exception is EndOfStreamException or DecoderFallbackException)
		{
			throw new IOException("Invalid bytecode function table.", exception);
		}
	}

	private void ValidateComponentFeatures(BinaryReader reader, int functionCount)
	{
		var count = reader.ReadUInt16();

		for (var index = 0; index < count; index++)
		{
			_ = ReadExactly(reader, reader.ReadUInt16());
			_ = ReadExactly(reader, 32);
			var fields = ReadExactly(reader, reader.ReadUInt16());
			_ = ReadExactly(reader, fields.Sum(field => ((PrimitiveType)field).StorageWidth()));
			_ = ReadExactly(reader, reader.ReadUInt16() * 2);
		}

		if (reader.BaseStream.Position == reader.BaseStream.Length)
			return;

		var marker = ReadExactly(reader, 4);
		var ownedJobs = marker.AsSpan().SequenceEqual("JOB2"u8);

		if (ownedJobs || marker.AsSpan().SequenceEqual("JOBS"u8))
		{
			if (ownedJobs && !BytecodeFeatures.Contains(OwnedNativeJobs))
				throw new IOException($"Runtime {ProductVersion} does not support owned native job payloads.");

			if (!BytecodeFeatures.Contains(NativeJobs))
				throw new IOException($"Runtime {ProductVersion} does not support native job submission.");

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("JUTC"u8))
		{
			if (!BytecodeFeatures.Contains(AbsoluteUtcJobs))
				throw new IOException($"Runtime {ProductVersion} does not support absolute UTC job scheduling.");

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("LIST"u8))
		{
			var layouts = reader.ReadUInt16();
			for (var index = 0; index < layouts; index++)
				_ = ReadExactly(reader, reader.ReadUInt16());

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("CONF"u8))
		{
			if (!BytecodeFeatures.Contains(ConfiguredComponents))
				throw new IOException($"Runtime {ProductVersion} does not support configured components.");
			for (var index = 0; index < count; index++)
				_ = ReadExactly(reader, reader.ReadUInt16());

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;
			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("KEYS"u8))
		{
			if (!BytecodeFeatures.Contains(TypedComponentKeys))
				throw new IOException($"Runtime {ProductVersion} does not support typed component keys.");

			var layouts = reader.ReadUInt16();

			for (var index = 0; index < layouts; index++)
			{
				_ = ReadExactly(reader, reader.ReadUInt16());
				_ = ReadExactly(reader, reader.ReadUInt16());
			}

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		var chained = marker.AsSpan().SequenceEqual("EVN2"u8);
		var owned = marker.AsSpan().SequenceEqual("EVN3"u8);

		if ((owned || chained || marker.AsSpan().SequenceEqual("EVNT"u8)) &&
		    !BytecodeFeatures.Contains(ComponentEvents))
			throw new IOException($"Runtime {ProductVersion} does not support component events.");

		if (chained && !BytecodeFeatures.Contains(ChainedEventConnections))
			throw new IOException($"Runtime {ProductVersion} does not support chained event connections.");

		if (owned && !BytecodeFeatures.Contains(OwnedEventPayloads))
			throw new IOException($"Runtime {ProductVersion} does not support owned event payloads.");

		if (owned || chained || marker.AsSpan().SequenceEqual("EVNT"u8))
		{
			for (var component = 0; component < count; component++)
			{
				var events = reader.ReadUInt16();

				for (var index = 0; index < events; index++)
				{
					_ = reader.ReadByte();
					_ = ReadExactly(reader, reader.ReadUInt16());
				}
			}

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("LIMT"u8))
		{
			if (!BytecodeFeatures.Contains(ApplicationResourceLimits))
				throw new IOException($"Runtime {ProductVersion} does not support application resource limits.");

			var limits = reader.ReadByte();
			HashSet<ApplicationResourceLimit> seen = [];

			if (limits == 0)
				throw new IOException("Invalid application resource limit table.");

			for (var index = 0; index < limits; index++)
			{
				var limit = (ApplicationResourceLimit)reader.ReadByte();
				var requested = reader.ReadUInt32();

				if (!Enum.IsDefined(limit) ||
				    !seen.Add(limit) ||
				    !ResourceLimits.TryGetValue(limit, out var maximum))
					throw new IOException($"Invalid or unsupported application resource limit '{limit}'.");

				if (requested > maximum)
					throw new IOException(
						$"Application resource limit {limit}: {requested} exceeds device maximum {maximum}.");
				if (requested == 0 &&
				    limit is ApplicationResourceLimit.Components or
					    ApplicationResourceLimit.ComponentDepth or >= ApplicationResourceLimit.Instructions)
					throw new IOException($"Application resource limit {limit} must be positive.");
			}

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("FAIL"u8))
		{
			if (!BytecodeFeatures.Contains(InitializationFailureCallbacks))
				throw new IOException($"Runtime {ProductVersion} does not support initialization failure callbacks.");

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("CDUP"u8))
		{
			if (!BytecodeFeatures.Contains(ConfigurationUpdates))
				throw new IOException($"Runtime {ProductVersion} does not support component configuration updates.");

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("BITS"u8))
		{
			if (!BytecodeFeatures.Contains(BitwiseOperations))
				throw new IOException($"Runtime {ProductVersion} does not support bitwise operations.");

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("INDX"u8))
		{
			if (!BytecodeFeatures.Contains(IndexedInlineStorage))
				throw new IOException($"Runtime {ProductVersion} does not support indexed inline storage.");

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (marker.AsSpan().SequenceEqual("DBGR"u8))
		{
			if (!BytecodeFeatures.Contains(StructuredDebugResults))
				throw new IOException($"Runtime {ProductVersion} does not support structured debug results.");

			var results = reader.ReadUInt16();
			HashSet<ushort> seenResults = [];
			if (results == 0 || results > functionCount)
				throw new IOException("Invalid debug result table.");

			for (var index = 0; index < results; index++)
			{
				var function = reader.ReadUInt16();
				if (function >= functionCount || !seenResults.Add(function))
					throw new IOException("Invalid or duplicate debug result function.");

				var length = reader.ReadUInt32();
				if (length == 0 || length > reader.BaseStream.Length - reader.BaseStream.Position)
					throw new IOException("Invalid debug result type.");

				_ = ReadExactly(reader, checked((int)length));
			}

			if (reader.BaseStream.Position == reader.BaseStream.Length)
				return;

			marker = ReadExactly(reader, 4);
		}

		if (!marker.AsSpan().SequenceEqual("LAYO"u8))
			throw new IOException("Unknown bytecode metadata.");

		if (!BytecodeFeatures.Contains(ReloadLayouts))
			throw new IOException($"Runtime {ProductVersion} does not support reload layout metadata.");

		if (count == 0)
			throw new IOException("Invalid component layout table.");

		_ = ReadExactly(reader, count * 32);
		if (reader.BaseStream.Position != reader.BaseStream.Length)
			throw new IOException("Trailing bytecode metadata.");
	}
}
