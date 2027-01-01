use hotpotato_vm::deployment::{
	FrameHeader, FrameProgress, FrameReceiver, MAX_PAYLOAD, RECEIVE_WINDOW,
};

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
			Ok(FrameProgress::Frame(frame)) => {
				outcomes.push(Ok((frame.header.correlation_id, frame.payload)))
			},
			Ok(FrameProgress::Pending) => {},
			Ok(FrameProgress::Credit { .. }) => panic!("unexpected credit for small frame"),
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

#[test]
fn acknowledges_exact_nonfinal_windows_without_consuming_the_next_request() {
	for length in [
		0,
		1,
		RECEIVE_WINDOW,
		RECEIVE_WINDOW + 1,
		14_381,
		MAX_PAYLOAD,
	] {
		let mut receiver = FrameReceiver::default();
		let payload = vec![0x33; length];
		let mut bytes = FrameHeader::new(1, 57, &payload).encode().to_vec();
		bytes.extend_from_slice(&payload);
		let mut offset = 0;
		let mut credits = Vec::new();
		let mut result = None;
		while offset < bytes.len() {
			let buffer = receiver.buffer();
			let count = (bytes.len() - offset).min(333).min(buffer.len());
			buffer[..count].copy_from_slice(&bytes[offset..offset + count]);
			offset += count;
			match receiver
				.received(count)
				.unwrap_or_else(|error| panic!("{}", error.message))
			{
				FrameProgress::Pending => {},
				FrameProgress::Credit {
					correlation_id,
					received,
				} => {
					assert_eq!(correlation_id, 57);
					assert_eq!(offset, FrameHeader::SIZE + received as usize);
					credits.push(received as usize);
				},
				FrameProgress::Frame(frame) => result = Some(frame),
			}
		}
		assert_eq!(
			credits,
			(RECEIVE_WINDOW..length)
				.step_by(RECEIVE_WINDOW)
				.collect::<Vec<_>>()
		);
		let frame = result.expect("complete frame");
		assert_eq!(frame.header.correlation_id, 57);
		assert_eq!(frame.payload, payload);
		assert!(!receiver.has_partial());
		assert_eq!(
			receive(&mut receiver, &FrameHeader::new(3, 58, &[]).encode(), 17),
			vec![Ok((58, Vec::new()))]
		);
	}
}

#[test]
fn expired_credit_window_does_not_activate_or_block_following_requests() {
	let mut receiver = FrameReceiver::default();
	let payload = vec![0x44; RECEIVE_WINDOW + 1];
	let mut bytes = FrameHeader::new(1, 81, &payload).encode().to_vec();
	bytes.extend_from_slice(&payload[..RECEIVE_WINDOW]);
	let mut offset = 0;
	let mut credits = 0;
	while offset < bytes.len() {
		let buffer = receiver.buffer();
		let count = (bytes.len() - offset).min(buffer.len());
		buffer[..count].copy_from_slice(&bytes[offset..offset + count]);
		offset += count;
		match receiver
			.received(count)
			.unwrap_or_else(|error| panic!("{}", error.message))
		{
			FrameProgress::Pending => {},
			FrameProgress::Credit {
				correlation_id,
				received,
			} => {
				assert_eq!(correlation_id, 81);
				assert_eq!(received as usize, RECEIVE_WINDOW);
				credits += 1;
			},
			FrameProgress::Frame(_) => panic!("incomplete frame activated"),
		}
	}
	assert_eq!(credits, 1);
	let expired = receiver.expire().expect("partial frame");
	assert_eq!(expired.correlation_id, 81);
	assert_eq!(expired.message, "incomplete payload");
	assert_eq!(
		receive(&mut receiver, &FrameHeader::new(3, 82, &[]).encode(), 17),
		vec![Ok((82, Vec::new()))]
	);
}

#[test]
fn does_not_accept_legacy_protocol_signature() {
	let mut legacy = FrameHeader::new(3, 1, &[]).encode();
	legacy[..4].copy_from_slice(b"HPD1");
	assert!(FrameHeader::decode(&legacy).is_none());
}
