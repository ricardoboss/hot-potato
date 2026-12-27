import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const website = fileURLToPath(new URL('../', import.meta.url));
const repository = resolve(website, '..');
const dir = mkdtempSync(join(tmpdir(), 'hotpotato-docs-'));
const cli = join(repository, 'src', 'HotPotato.Cli', 'bin', 'Release', 'net11.0', 'hotpotato.dll');
const vm = join(repository, 'runtime', 'target', 'release', process.platform === 'win32' ? 'hotpotato-vm.exe' : 'hotpotato-vm');

function run(command, args) {
	const output = spawnSync(command, args, { cwd: repository, encoding: 'utf8' });

	if (output.error || output.status !== 0) {
		throw new Error(output.error?.message ?? [output.stdout, output.stderr].join('\n'));
	}

	return output.stdout.trim();
}

function check(page, cases, all = false) {
	const markdown = readFileSync(join(website, 'src', 'content', 'docs', page + '.md'), 'utf8');
	const blocks = Array.from(markdown.matchAll(/```csharp[^\n]*\n([\s\S]*?)\n```/g), (match) => match[1]);

	if (!blocks.length) {
		throw new Error('No source example in ' + page);
	}

	const file = join(dir, page.replaceAll('/', '-') + '.hp');
	const image = file + 'bc';
	writeFileSync(file, (all ? blocks.join('\n\n') : blocks[0]) + '\n');
	run('dotnet', [cli, 'compile', file, '--output', image]);

	for (const [name, expected, ...args] of cases) {
		const actual = run(vm, [image, name, ...args]);

		if (actual !== expected) {
			throw new Error(page + ': expected ' + expected + ', got ' + actual);
		}

		console.log(page + ': ' + name + ' = ' + actual);
	}
}

try {
	run('dotnet', ['build', 'src/HotPotato.Cli', '-c', 'Release']);
	run('cargo', ['build', '--manifest-path', 'runtime/Cargo.toml', '--release', '--locked']);

	check('getting-started/first-program', [['Answer', '42']]);
	check('getting-started/projects', [['Double', '42', '21']]);
	check('tutorials/fibonacci', [['Fibonacci', '55', '10']]);
	check('tutorials/scalars', [
		['Add', '5', '2', '3'],
		['Difference', '-2', '3', '5'],
		['Narrow', '255', '255'],
		['Widen', '-128', '-128'],
	]);
	check('tutorials/device-loop', [['Answer', '42']]);
	check('language/tour', [['Double', '42', '21'], ['Sum', '45', '10']], true);
}
finally {
	rmSync(dir, { recursive: true, force: true });
}
