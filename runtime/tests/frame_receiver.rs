use hotpotato_vm::deployment::{FrameHeader, FrameReceiver};

fn receive(
	receiver: &mut FrameReceiver,
	bytes: &[u8],
	chunk: usize,
) -> Vec<Result<(u32, Vec<u8>), &'static str>> {
	let mut outcomes = Vec::new();
	let mut offset = 0;
	while offset < bytes.len() {
		let buffer = receiver.buffer();
		let count = (bytes.len() - offset).min(chunk).min(buffer.len());
		buffer[..count].copy_from_slice(&bytes[offset..offset + count]);
		offset += count;
		match receiver.received(count) {
			Ok(Some(frame)) => outcomes.push(Ok((frame.header.correlation_id, frame.payload))),
			Ok(None) => {},
			Err(error) => outcomes.push(Err(error.message)),
		}
	}
	outcomes
}

#[test]
fn accepts_chunked_frames_and_resynchronizes() {
	let mut reader = FrameReceiver::default();
	let payload = vec![0x55; 1025];
	let mut bytes = b"junkHPH".to_vec();
	bytes.extend_from_slice(&FrameHeader::new(1, 41, &payload).encode());
	bytes.extend_from_slice(&payload);
	bytes.extend_from_slice(&FrameHeader::new(3, 42, &[]).encode());
	assert_eq!(
		receive(&mut reader, &bytes, 7),
		vec![Ok((41, payload)), Ok((42, Vec::new()))]
	);
	assert!(!reader.has_partial());
}

#[test]
fn expiry_and_checksum_errors_leave_reader_ready() {
	let mut reader = FrameReceiver::default();
	let header = FrameHeader::new(1, 44, b"abc").encode();
	assert!(receive(&mut reader, &header, 2).is_empty());
	assert!(receive(&mut reader, b"a", 1).is_empty());
	let expired = reader.expire().unwrap();
	assert_eq!(expired.correlation_id, 44);
	assert_eq!(expired.message, "incomplete payload");
	let mut damaged = header.to_vec();
	damaged.extend_from_slice(b"abd");
	damaged.extend_from_slice(&FrameHeader::new(3, 45, &[]).encode());
	assert_eq!(
		receive(&mut reader, &damaged, 4),
		vec![Err("invalid checksum"), Ok((45, Vec::new()))]
	);
	assert!(reader.expire().is_none());
}
