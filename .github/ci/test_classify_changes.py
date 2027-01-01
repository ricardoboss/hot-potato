import unittest

from classify_changes import JOBS, classify


class ChangeClassificationTests(unittest.TestCase):
    def test_project_notes_skip_heavy_jobs(self):
        self.assertEqual(classify(["README.md", "TODO.md", "docs/releasing.md", "runtime/README.md"]), set())

    def test_cli_changes_include_compiler_vm_only(self):
        self.assertEqual(classify(["src/HotPotato.Cli/Program.cs"]), {"compiler_vm"})

    def test_grammar_changes_include_consumers(self):
        self.assertEqual(classify(["src/HotPotato.Grammar/HotPotato.g4"]), {"compiler_vm", "zed", "vscode", "website"})

    def test_sdk_and_examples_include_consumers(self):
        self.assertEqual(classify(["sdk/Core.hp", "examples/Clock.hp"]), {"compiler_vm", "zed", "website"})

    def test_independent_changes(self):
        self.assertEqual(classify(["runtime/flasher/src/main.rs"]), {"flasher"})
        self.assertEqual(classify(["editors/zed/languages/hot-potato/highlights.scm"]), {"zed"})
        self.assertEqual(classify(["editors/vscode/extension.cjs"]), {"vscode"})
        self.assertEqual(classify([".github/actions/package-vscode/action.yml"]), {"vscode"})
        self.assertEqual(classify(["website/content/reference/cli.md"]), {"website"})

    def test_vm_core_changes_include_web_vm(self):
        self.assertEqual(classify(["runtime/src/lib.rs"]), {"compiler_vm", "website"})

    def test_shared_rust_configuration(self):
        self.assertEqual(classify(["runtime/rustfmt.toml"]), {"compiler_vm", "flasher"})
        self.assertEqual(classify(["runtime/.cargo/config.toml"]), {"compiler_vm", "flasher", "website"})

    def test_shared_or_unknown_inputs_run_everything(self):
        self.assertEqual(classify(["Directory.Packages.props"]), JOBS)
        self.assertEqual(classify([".github/ci/classify_changes.py"]), JOBS)


if __name__ == "__main__":
    unittest.main()
