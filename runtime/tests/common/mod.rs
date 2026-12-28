fn function(image: &mut Vec<u8>, name: &str, ty: u8, code: &[u8]) {
	image.extend_from_slice(&(name.len() as u16).to_le_bytes());
	image.extend_from_slice(name.as_bytes());
	image.push(ty);
	image.extend_from_slice(&[0, 0, 0, 0]);
	image.extend_from_slice(&(code.len() as u32).to_le_bytes());
	image.extend_from_slice(code);
}

pub fn application(functions: &[(&str, &[u8])]) -> Vec<u8> {
	let mut image = b"HPBC\x01\x00".to_vec();
	image.extend_from_slice(&((functions.len() + 1) as u16).to_le_bytes());
	for (name, code) in functions {
		function(&mut image, name, 8, code);
	}
	function(&mut image, "Start", 10, &[14, 13, 0, 0, 9]);
	image.extend_from_slice(&[1, 0, 4, 0]);
	image.extend_from_slice(b"Root");
	image.extend_from_slice(&[0; 32]);
	image.extend_from_slice(&[0, 0, 0, 0]);
	image
}

pub fn answer(value: u8) -> [u8; 12] {
	[15, 1, 8, value, 0, 0, 0, 0, 0, 0, 0, 9]
}
