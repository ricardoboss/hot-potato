use hotpotato_vm::deployment::{Deployment, INVOKE, MAX_PAYLOAD, UPLOAD};
use wasm_bindgen::prelude::*;

#[wasm_bindgen]
pub fn invoke(image: &[u8], request: &str) -> Result<String, JsValue> {
	if image.len() > MAX_PAYLOAD {
		return Err(JsValue::from_str(
			"Bytecode exceeds the device image budget",
		));
	}

	let mut deployment = Deployment::default();
	deployment
		.handle(UPLOAD, image.to_vec())
		.map_err(|error| JsValue::from_str(error.message()))?;

	deployment
		.handle(INVOKE, request.as_bytes().to_vec())
		.map_err(|error| JsValue::from_str(error.message()))
		.and_then(|payload| String::from_utf8(payload).map_err(|_| JsValue::from_str("invalid invocation response")))
}
