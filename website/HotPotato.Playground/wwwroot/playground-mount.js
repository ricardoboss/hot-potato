export async function mount() {
	for (const target of document.querySelectorAll('[data-playground]')) {
		try {
			await Blazor.rootComponents.add(target, 'hotpotato-playground', {
				source: target.dataset.source,
				function: target.dataset.function,
				arguments: target.dataset.arguments ?? '',
				showControlsByDefault: target.dataset.expanded === 'true',
			});
		} catch (error) {
			const notice = document.createElement('p');
			notice.textContent = 'Playground initialization failed: ' + error.message;
			target.append(notice);
		}
	}
}

document.addEventListener('scroll', event => {
	const editor = event.target;
	if (!(editor instanceof HTMLTextAreaElement) || !editor.closest('.source-editor')) return;
	const overlay = editor.parentElement.querySelector('.source-highlight');
	overlay.scrollTop = editor.scrollTop;
	overlay.scrollLeft = editor.scrollLeft;
}, true);
