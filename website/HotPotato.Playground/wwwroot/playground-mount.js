export async function mount() {
	for (const target of document.querySelectorAll('[data-playground]')) {
		try {
			await Blazor.rootComponents.add(target, 'hotpotato-playground', {
				source: target.dataset.source,
				function: target.dataset.function,
				arguments: target.dataset.arguments ?? '',
			});
		} catch (error) {
			const notice = document.createElement('p');
			notice.textContent = 'Playground initialization failed: ' + error.message;
			target.append(notice);
		}
	}
}
