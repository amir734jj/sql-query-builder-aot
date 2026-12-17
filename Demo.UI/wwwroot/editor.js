(() => {
  const monacoRoot = "https://cdn.jsdelivr.net/npm/monaco-editor@0.52.2/min/";
  let editor;

  window.MonacoEnvironment = {
    getWorkerUrl: () => new URL("monaco-worker.js", document.baseURI).href
  };

  window.demoEditor = {
    async initialize(source) {
      if (typeof window.require !== "function") {
        throw new Error("The Monaco CDN loader could not be loaded.");
      }

      window.require.config({ paths: { vs: `${monacoRoot}vs` } });
      await new Promise((resolve, reject) => window.require(["vs/editor/editor.main"], resolve, reject));
      editor = window.monaco.editor.create(document.getElementById("code-editor"), {
        value: source,
        language: "csharp",
        theme: "vs-dark",
        ariaLabel: "C# program",
        automaticLayout: true,
        minimap: { enabled: false },
        scrollBeyondLastLine: false,
        tabSize: 4
      });
      editor.addCommand(window.monaco.KeyMod.CtrlCmd | window.monaco.KeyCode.Enter, () => {
        const run = document.getElementById("run");
        if (run && !run.disabled) run.click();
      });
    },
    getValue() {
      return editor.getValue();
    },
    setExpanded(expanded) {
      const container = document.getElementById("code-editor").parentElement;
      container.classList.toggle("ratio-21x9", !expanded);
      container.classList.toggle("ratio-16x9", expanded);
    },
    setValue(source, focusEditor) {
      editor.setValue(source);
      if (focusEditor) editor.focus();
    },
    dispose() {
      editor.dispose();
      editor = undefined;
    }
  };
})();
