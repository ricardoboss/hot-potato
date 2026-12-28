use hotpotato_vm::{deployment::MAX_PAYLOAD, invoke_local};
use wasm_bindgen::prelude::*;

#[wasm_bindgen]
pub fn invoke(image: &[u8], request: &str) -> Result<String, JsValue> {
	if image.len() > MAX_PAYLOAD {
		return Err(JsValue::from_str("Bytecode exceeds the device image budget"));
	}
	invoke_local(image, request).map_err(|error| JsValue::from_str(&error))
}
