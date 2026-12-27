// Start the client runtime. Bootstrap mounts the editors after its first render.
try {
	await Blazor.start();
} catch (error) {
	for (const target of document.querySelectorAll('[data-playground]')) {
		const notice = document.createElement('p');
		notice.textContent = 'Playground initialization failed: ' + error.message;
		target.append(notice);
	}
}
