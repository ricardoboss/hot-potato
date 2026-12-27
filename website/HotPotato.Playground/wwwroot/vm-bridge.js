import init, { invoke } from './vm/hotpotato_web.js';

const ready = init();
export async function run(image, request) {
	await ready;
	return invoke(image, request);
}
