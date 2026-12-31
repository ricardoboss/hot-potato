import { mount, unmount, ready } from './playground-mount.js';

let runtime;

function start() {
	runtime ??= (async () => {
		if (!window.Blazor) {
			await new Promise((resolve, reject) => {
				const script = document.createElement('script');
				script.src = document.body.dataset.blazorScript;
				script.setAttribute('autostart', 'false');
				script.onload = resolve;
				script.onerror = () => reject(new Error('Could not load the browser compiler.'));
				document.body.append(script);
			});
		}
		await Blazor.start();
		await Promise.race([
			ready,
			new Promise((_, reject) => setTimeout(() => reject(new Error('Browser compiler renderer did not start.')), 10000)),
		]);
	})();
	return runtime;
}

export async function mountPlaygrounds(root) {
	if (!root.querySelector('[data-playground]')) return;
	try {
		await start();
		if (root.isConnected) await mount(root);
	} catch (error) {
		for (const target of root.querySelectorAll('[data-playground]')) {
			const notice = document.createElement('p');
			notice.textContent = 'Playground initialization failed: ' + error.message;
			target.append(notice);
		}
	}
}

export async function unmountPlaygrounds(root) {
	await unmount(root);
}
