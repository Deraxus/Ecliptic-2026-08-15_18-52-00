import { TYPES, CLOTHES, EMOTIONS, SIDES, newFrame, newAnswer, newDocument, readDocument, readCatalog,
  frameMap, pathKey, sequenceAt, frameAt, findFramePath, referencedIds, validateDocument, canChoose, buildRoute } from "./model.js?v=20261224-1";

const $ = id => document.getElementById(id);
const DRAFT_KEY = "ecliptic.scenario.draft.v1";
const CATALOG_KEY = "ecliptic.scenario.catalog.v1";
const emptyCatalog = { schemaVersion: 1, initialBackgroundId: "", characters: [], backgrounds: [], stats: [] };
let chapter, catalog = emptyCatalog;
let selection = { path: null, id: "" };
let collapsedChoices = new Set(), expandedBranches = new Set(), previewChoices = new Map();
let route = [], previewIndex = -1, currentPreview = null, validationErrors = [];
let previewEnded = false;
let hasEdits = false, saveTimer, toastTimer, dragPath, dialogMode = "edit";

function node(tag, props = {}, ...children) {
  const element = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (key === "className" || key === "textContent") element[key] = value;
    else if (key.startsWith("on")) element.addEventListener(key.slice(2).toLowerCase(), value);
    else if (key === "value") element.value = value ?? "";
    else if (key === "checked" || key === "disabled" || key === "draggable") element[key] = Boolean(value);
    else if (value != null) element.setAttribute(key, value);
  }
  for (const child of children.flat(Infinity)) {
    if (child == null) continue;
    element.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
  return element;
}

function button(text, onClick, className = "secondary", extra = {}) {
  return node("button", { type: "button", className, onClick, ...extra }, text);
}
function field(label, control) { return node("label", { className: "field" }, node("span", {}, label), control); }
function input(value, onInput, extra = {}) {
  return node("input", { type: "text", value, onInput: event => onInput(event.target.value), ...extra });
}
function textarea(value, onInput, rows = 4) {
  return node("textarea", { rows, value, onInput: event => onInput(event.target.value) });
}
function select(value, choices, onChange, label) {
  const control = node("select", { "aria-label": label, onChange: event => onChange(event.target.value) });
  if (!choices.some(option => option.value === value)) choices = [...choices, { value, label: value || "Не выбрано" }];
  for (const option of choices) control.append(node("option", { value: option.value }, option.label));
  control.value = value;
  return control;
}
function options(dictionary) { return Object.entries(dictionary).map(([value, label]) => ({ value, label })); }
function assets(items, emptyLabel = "Выберите…") {
  return [{ value: "", label: emptyLabel }, ...items.map(item => ({ value: item.id, label: item.name }))];
}
function checkbox(label, checked, onChange) {
  return node("label", { className: "check-line" }, node("input", { type: "checkbox", checked,
    onChange: event => onChange(event.target.checked) }), label);
}
function image(source, className, alt = "") {
  const element = node("img", { className, alt });
  setImage(element, source);
  return element;
}
function setImage(element, source) {
  // Catalog previews are inert, embedded PNG or JPEG files exported by Unity.
  if (typeof source === "string" && /^data:image\/(png|jpeg);base64,/i.test(source)) {
    if (element.getAttribute("src") !== source) element.src = source;
    element.hidden = false;
  } else {
    element.removeAttribute("src");
    element.hidden = true;
  }
}

function showToast(message) {
  clearTimeout(toastTimer);
  $("toast").textContent = message;
  $("toast").hidden = false;
  toastTimer = setTimeout(() => { $("toast").hidden = true; }, 5000);
}

function storeDraft() {
  clearTimeout(saveTimer);
  try {
    localStorage.setItem(DRAFT_KEY, JSON.stringify({ chapter, hasEdits }));
    $("save-status").textContent = "✓ Сохранено в браузере";
    $("save-status").classList.remove("error");
  } catch {
    $("save-status").textContent = "Черновик не сохранён";
    $("save-status").classList.add("error");
  }
}

function changed({ editor = false, tree = true, structure = false } = {}) {
  hasEdits = true;
  previewEnded = false;
  $("save-status").textContent = "Сохранение…";
  clearTimeout(saveTimer);
  saveTimer = setTimeout(storeDraft, 180);
  if (structure) previewChoices.clear();
  renderHeader();
  if (tree) renderTree();
  renderPreview();
  if (editor) renderEditor();
  renderValidation();
}

function selectedFrame() {
  return selection.path ? frameAt(chapter, selection.path) : frameMap(chapter).get(selection.id);
}

function displayNumber(frame) { return String(chapter.frames.indexOf(frame) + 1).padStart(2, "0"); }
function framesLabel(count) {
  const last = count % 10, lastTwo = count % 100;
  const noun = lastTwo >= 11 && lastTwo <= 14 ? "фреймов" : last === 1 ? "фрейм" :
    last >= 2 && last <= 4 ? "фрейма" : "фреймов";
  return count + " " + noun;
}
function shortType(type) { return type === "CharacterText" ? "Реплика" : TYPES[type] || type; }
function chapterName() {
  return "Глава " + (chapter.chapterNumber || 1) + (chapter.chapterTitle ? " · " + chapter.chapterTitle : "");
}

function renderHeader() {
  $("chapter-title").textContent = chapterName();
  $("story-title").textContent = chapter.storyTitle || "Новая история";
  $("crumb-chapter").textContent = chapterName();
  const frame = selectedFrame();
  $("crumb-frame").textContent = frame ? "Фрейм " + displayNumber(frame) : "Нет фрейма";
}

function selectPath(path, reveal = true) {
  const frame = frameAt(chapter, path);
  if (!frame) return;
  selection = { path: [...path], id: frame.id };
  previewEnded = false;
  for (let index = 0; index + 2 < path.length; index += 2) {
    collapsedChoices.delete(pathKey(path.slice(0, index + 1)));
    expandedBranches.add(pathKey(path.slice(0, index + 2)));
  }
  renderAll();
  if (reveal) $("frame-list").querySelector(".selected")?.scrollIntoView({ block: "nearest" });
}

function selectOrphan(id) {
  selection = { path: null, id };
  previewEnded = false;
  renderAll();
}

function navigateToFrame(id) {
  const path = selection.id === id && selection.path ? selection.path : findFramePath(chapter, id);
  if (path) selectPath(path);
  else {
    selectOrphan(id);
    $("frame-list").querySelector(".selected")?.scrollIntoView({ block: "nearest" });
  }
  const editor = $("frame-editor");
  editor.scrollTop = 0;
  const heading = editor.querySelector("h1");
  heading?.focus({ preventScroll: true });
  heading?.scrollIntoView({ block: "nearest" });
}

function renderAll() {
  renderHeader(); renderTree(); renderPreview(); renderEditor(); renderValidation();
}

function selectFirst() {
  previewEnded = false;
  if (chapter.mainFrames.length) selectPath([0], false);
  else {
    selection = { path: null, id: chapter.frames[0]?.id || "" };
    renderAll();
  }
}

function renderTree() {
  const list = $("frame-list");
  const scroll = list.scrollTop;
  list.replaceChildren();
  $("frame-count").textContent = framesLabel(chapter.frames.length) + " · " + chapter.mainFrames.length + " в основной линии";
  const map = frameMap(chapter);
  const selectedKey = selection.path ? pathKey(selection.path) : "";

  function deleteButton(frame, path) {
    const label = "Удалить фрейм " + displayNumber(frame);
    return button("×", () => removeFrame({ path, id: frame.id }), "frame-delete", { "aria-label": label, title: label });
  }

  function drawSequence(ids, prefix, parent, ancestors) {
    ids.forEach((id, index) => {
      const path = [...prefix, index];
      const frame = map.get(id);
      if (!frame) {
        parent.append(node("div", { className: "muted small" }, "Отсутствует: " + id));
        return;
      }
      const key = pathKey(path);
      const row = node("div", { className: "frame-row" + (selectedKey === key ? " selected" : ""),
        draggable: true, "data-path": key,
        onDragStart: event => { dragPath = path; event.dataTransfer.effectAllowed = "move"; event.dataTransfer.setData("text/plain", key); },
        onDragEnd: () => { dragPath = null; row.classList.remove("drag-target"); },
        onDragOver: event => {
          if (sameSequence(dragPath, path)) { event.preventDefault(); row.classList.add("drag-target"); }
        },
        onDragLeave: () => row.classList.remove("drag-target"),
        onDrop: event => {
          event.preventDefault(); row.classList.remove("drag-target");
          if (sameSequence(dragPath, path)) reorder(dragPath, path.at(-1));
          dragPath = null;
        }
      });
      row.append(button("", () => selectPath(path, false), "open-frame", { "aria-label": "Фрейм " + displayNumber(frame) }));
      row.firstChild.append(node("span", { className: "frame-indicator", "aria-hidden": "true" },
        frame.type === "ChooseOptions" ? "⑂" : frame.type === "CharacterText" ? "▱" : frame.type === "Cutscene" ? "▧" : "≡"),
        node("span", { className: "frame-number" }, displayNumber(frame)),
        node("span", { className: "frame-description" },
          node("strong", {}, shortType(frame.type)), node("small", {}, frame.text.trim() || "Без текста")));
      const hasBranches = frame.type === "ChooseOptions" && !ancestors.has(id);
      const visible = hasBranches && !collapsedChoices.has(key);
      if (hasBranches) row.append(button(visible ? "⌄" : "›", () => {
        if (collapsedChoices.has(key)) collapsedChoices.delete(key); else collapsedChoices.add(key);
        renderTree();
      }, "tree-toggle", { "aria-label": visible ? "Свернуть выбор" : "Развернуть выбор", "aria-expanded": visible }));
      row.append(deleteButton(frame, path));
      parent.append(row);
      if (!visible) return;

      const branches = node("div", { className: "branch-list" });
      const nextAncestors = new Set(ancestors).add(id);
      frame.answers.forEach((answer, answerIndex) => {
        const branchPath = [...path, answerIndex];
        const branchKey = pathKey(branchPath);
        const open = expandedBranches.has(branchKey) || (selectedKey.startsWith(branchKey + "/"));
        const name = button("", () => {
          if (open) expandedBranches.delete(branchKey); else expandedBranches.add(branchKey);
          renderTree();
        }, "branch-name", { "aria-expanded": open });
        name.append(document.createTextNode(answer.text || "Вариант " + (answerIndex + 1)), node("span", {}, framesLabel(answer.frames.length)));
        branches.append(node("div", { className: "branch-heading" },
          button(open ? "⌄" : "›", () => { if (open) expandedBranches.delete(branchKey); else expandedBranches.add(branchKey); renderTree(); }, "tree-toggle", { "aria-label": "Развернуть ветку" }),
          name, button("+", () => addFrame(branchPath, answer.frames.length), "icon-button", { title: "Добавить фрейм в ветку" })));
        if (open) {
          const children = node("div", { className: "branch-list" });
          drawSequence(answer.frames, branchPath, children, nextAncestors);
          children.append(button("+ Фрейм в ветке", () => addFrame(branchPath, answer.frames.length), "tree-add"));
          branches.append(children);
        }
      });
      parent.append(branches);
    });
  }
  if (chapter.mainFrames.length) drawSequence(chapter.mainFrames, [], list, new Set());
  else list.append(node("p", { className: "muted small" }, "Основная линия пуста."));
  const referenced = referencedIds(chapter);
  const orphans = chapter.frames.filter(frame => !referenced.has(frame.id));
  if (orphans.length) {
    const section = node("div", { className: "orphans" }, node("h3", { className: "small muted" }, "Не подключены"));
    for (const frame of orphans)
      section.append(node("div", { className: "frame-row" + (!selection.path && selection.id === frame.id ? " selected" : "") },
        button(displayNumber(frame) + " · " + shortType(frame.type), () => selectOrphan(frame.id), "open-frame"),
        button("↥", () => { chapter.mainFrames.push(frame.id); hasEdits = true; storeDraft(); selectPath([chapter.mainFrames.length - 1]); },
          "icon-button", { title: "Добавить в конец основной линии" }), deleteButton(frame, null)));
    list.append(section);
  }
  list.scrollTop = scroll;
}

function sameSequence(a, b) { return a && b && pathKey(a.slice(0, -1)) === pathKey(b.slice(0, -1)); }

function addFrame(prefix, index) {
  const sequence = sequenceAt(chapter, prefix);
  if (!sequence) return;
  const frame = newFrame();
  chapter.frames.push(frame);
  sequence.splice(index, 0, frame.id);
  if (prefix.length) expandedBranches.add(pathKey(prefix));
  previewChoices.clear();
  hasEdits = true;
  storeDraft();
  selectPath([...prefix, index]);
  $("frame-editor").scrollTop = 0;
  $("frame-editor").querySelector("textarea")?.focus();
}

function reorder(path, target) {
  const prefix = path.slice(0, -1);
  const sequence = sequenceAt(chapter, prefix);
  const from = path.at(-1);
  if (!sequence || target < 0 || target >= sequence.length || from === target) return;
  const [id] = sequence.splice(from, 1);
  sequence.splice(target, 0, id);
  previewChoices.clear();
  hasEdits = true;
  storeDraft();
  selectPath([...prefix, target]);
}

function removeFrame(target = selection) {
  const path = target.path;
  const frame = path ? frameAt(chapter, path) : frameMap(chapter).get(target.id);
  if (!frame || !window.confirm(`Удалить фрейм ${displayNumber(frame)}?`)) return;
  if (path) {
    const prefix = path.slice(0, -1);
    const sequence = sequenceAt(chapter, prefix);
    const index = path.at(-1);
    sequence.splice(index, 1);
    if (!referencedIds(chapter).has(frame.id)) chapter.frames = chapter.frames.filter(item => item.id !== frame.id);
    previewChoices.clear();
    hasEdits = true;
    storeDraft();
    if (sequence.length) selectPath([...prefix, Math.min(index, sequence.length - 1)]);
    else if (prefix.length) selectPath(prefix.slice(0, -1));
    else selectFirst();
  } else {
    chapter.frames = chapter.frames.filter(item => item.id !== frame.id);
    hasEdits = true;
    storeDraft();
    selectFirst();
  }
}

function contextLabel() {
  if (!selection.path) return "Не подключён к основной линии";
  if (selection.path.length < 3) return "Основная линия";
  const parent = frameAt(chapter, selection.path.slice(0, -2));
  return "Выбор / " + (parent?.answers[selection.path.at(-2)]?.text || "Ветка");
}

function renderEditor() {
  const container = $("frame-editor");
  const scroll = container.scrollTop;
  container.replaceChildren();
  const frame = selectedFrame();
  container.classList.toggle("choice-editor", frame?.type === "ChooseOptions");
  if (!frame) {
    container.append(node("div", { className: "empty-editor" }, node("h2", {}, "Начните главу"),
      node("p", { className: "muted" }, "Добавьте первый фрейм в основную линию."),
      button("+ Фрейм", () => addFrame([], 0), "primary")));
    return;
  }
  const path = selection.path;
  const sequence = path ? sequenceAt(chapter, path.slice(0, -1)) : null;
  const index = path?.at(-1) ?? 0;
  const head = node("div", { className: "editor-header" },
    node("div", {}, node("h1", { tabindex: "-1" }, "Фрейм " + displayNumber(frame)), node("p", {}, contextLabel())));
  if (sequence) head.append(node("div", { className: "move-actions" },
    button("↑", () => reorder(path, index - 1), "secondary", { disabled: index === 0, title: "Переместить выше" }),
    button("↓", () => reorder(path, index + 1), "secondary", { disabled: index === sequence.length - 1, title: "Переместить ниже" })));
  container.append(head, field("Тип фрейма", select(frame.type, options(TYPES), value => {
    if (value === "MiddleText" || frame.type === "MiddleText") frame.hideCharacters = value === "MiddleText";
    frame.type = value;
    if (value === "ChooseOptions" && frame.answers.length === 0) frame.answers.push(newAnswer(), newAnswer());
    changed({ editor: true, structure: true });
  }, "Тип фрейма")),
    field(frame.type === "ChooseOptions" ? "Текст вопроса" : frame.type === "CharacterText" ? "Текст реплики" : "Текст фрейма",
      textarea(frame.text, value => { frame.text = value; changed(); }, frame.type === "ChooseOptions" ? 2 : 4)));
  const character = catalog.characters.find(item => item.id === frame.characterId);
  const isChoice = frame.type === "ChooseOptions";
  const characterFields = node("div", { className: "field-grid" + (isChoice ? " compact-grid" : "") });
  const clothingOptions = character ? [...new Set(character.poses.map(pose => pose.clothes))]
    .map(value => ({ value, label: CLOTHES[value] || value })) : options(CLOTHES);
  const emotionOptions = character ? [...new Set(character.poses.filter(pose => pose.clothes === frame.clothes).map(pose => pose.emotion))]
    .map(value => ({ value, label: EMOTIONS[value] || value })) : options(EMOTIONS);
  function chooseCompatiblePose(nextCharacter) {
    const pose = nextCharacter?.poses.find(item => item.clothes === frame.clothes && item.emotion === frame.emotion) ||
      nextCharacter?.poses.find(item => item.clothes === frame.clothes) || nextCharacter?.poses[0];
    if (pose) { frame.clothes = pose.clothes; frame.emotion = pose.emotion; }
  }
  characterFields.append(field("Персонаж", select(frame.characterId, assets(catalog.characters, "Без персонажа"), value => {
    frame.characterId = value; chooseCompatiblePose(catalog.characters.find(item => item.id === value));
    changed({ editor: true });
  }, "Персонаж")), field("Эмоция", select(frame.emotion, emotionOptions, value => {
    frame.emotion = value; changed();
  }, "Эмоция")), field("Одежда", select(frame.clothes, clothingOptions, value => {
    frame.clothes = value; chooseCompatiblePose(character); changed({ editor: true });
  }, "Одежда")));
  const sides = frame.side === "AllSides" || frame.side === "Centre" ? options(SIDES) : options(SIDES).filter(option => option.value === "Left" || option.value === "Right");
  const position = node("div", { className: "segmented" });
  for (const side of sides) position.append(button(side.label, () => { frame.side = side.value; changed({ editor: true }); },
    frame.side === side.value ? "active" : "", { "aria-pressed": frame.side === side.value }));
  characterFields.append(field("Позиция", position));
  if (isChoice) container.append(characterFields);
  else container.append(node("section", { className: "form-section" }, node("h3", {}, "Персонаж"), characterFields));

  const frameBackground = catalog.backgrounds.find(item => item.id === frame.backgroundId);
  const inherited = currentPreview && currentPreview.frame.id === frame.id ? currentPreview.backgroundId : catalog.initialBackgroundId;
  const shownBackground = frame.changeBackground ? frameBackground : catalog.backgrounds.find(item => item.id === inherited);
  const controls = node("div", { className: "background-controls" },
    node("p", { className: "small muted" }, frame.changeBackground ? "Фон фрейма" : "Текущий фон"),
    checkbox("Сменить фон", frame.changeBackground, value => {
      frame.changeBackground = value;
      if (value && !frame.backgroundId) frame.backgroundId = catalog.initialBackgroundId || catalog.backgrounds[0]?.id || "";
      renderPreview(); changed({ editor: true });
    }));
  if (frame.changeBackground) controls.append(field("Фон", select(frame.backgroundId, assets(catalog.backgrounds), value => {
    frame.backgroundId = value; renderPreview(); changed({ editor: true });
  }, "Фон")));
  else if (shownBackground) controls.append(node("div", { className: "small" }, shownBackground.name));
  const backgroundSettings = node("div", {}, node("div", { className: "background-row" },
    image(shownBackground?.image, "background-thumb", "Фон"), controls),
    checkbox("Скрыть персонажей", frame.hideCharacters, value => { frame.hideCharacters = value; changed(); }));
  if (isChoice) container.append(node("details", { className: "details-section" }, node("summary", {}, "Фон и видимость"), backgroundSettings));
  else container.append(node("section", { className: "form-section" }, node("h3", {}, "Фон"), backgroundSettings));

  if (isChoice) {
    const choices = node("section", {}, node("div", { className: "section-heading" }, node("h3", {}, "Варианты ответа"),
      button("+ Вариант", () => { frame.answers.push(newAnswer()); changed({ editor: true, structure: true }); }, "secondary")));
    frame.answers.forEach((answer, answerIndex) => choices.append(answerCard(frame, answer, answerIndex)));
    choices.append(node("p", { className: "small muted" }, "После завершения ветки история продолжится по основной линии."));
    container.append(choices);
  }

  container.append(node("div", { className: "editor-footer" },
    button("Удалить фрейм", () => removeFrame(), "danger"),
    button("Сохранить изменения", () => { storeDraft(); showToast("Изменения сохранены в браузере."); }, "primary")));
  container.scrollTop = scroll;
}

function answerCard(frame, answer, index) {
  const card = node("article", { className: "answer-card" },
    node("div", { className: "answer-title" }, node("span", { className: "answer-index" }, index + 1),
      input(answer.text, value => { answer.text = value; changed(); }, { placeholder: "Текст варианта ответа", "aria-label": "Текст варианта " + (index + 1) }),
      button("×", () => {
        if (answer.frames.length && !window.confirm("Удалить вариант? Фреймы ветки останутся в разделе «Не подключены», если на них нет других ссылок.")) return;
        frame.answers.splice(index, 1); changed({ editor: true, structure: true });
      }, "icon-button", { title: "Удалить вариант" })));
  const statsOptions = assets(catalog.stats);
  function ruleGroup(kind, label, addLabel) {
    const rules = answer[kind];
    const group = node("div", {}, node("div", { className: "rule-heading" }, node("strong", {}, label),
      rules.length === 0 ? node("span", { className: "muted" }, "Нет") : null,
      button(addLabel, () => { rules.push({ statId: catalog.stats[0]?.id || "", amount: kind === "requirements" ? 1 : 0 }); changed({ editor: true }); }, "text-button")));
    rules.forEach((rule, ruleIndex) => group.append(node("div", { className: "rule-row" },
      select(rule.statId, statsOptions, value => { rule.statId = value; changed({ tree: false }); }, label),
      kind === "requirements" ? node("span", { className: "threshold-label" }, "≥") : null,
      node("input", { type: "number", step: "1", value: rule.amount, "aria-label": "Значение характеристики",
        onInput: event => { rule.amount = event.target.value === "" ? null : Number(event.target.value); changed({ tree: false }); } }),
      button("×", () => { rules.splice(ruleIndex, 1); changed({ editor: true }); }, "icon-button", { title: "Удалить характеристику" }))));
    return group;
  }
  card.append(ruleGroup("requirements", "Условия", "+ Условие"), ruleGroup("changes", "Изменение статов", "+ Изменение"));
  const path = selection.path;
  const branchPath = path ? [...path, index] : null;
  card.append(node("div", { className: "branch-action" },
    button(framesLabel(answer.frames.length) + " · Открыть ветку →", () => {
      if (!branchPath) return;
      expandedBranches.add(pathKey(branchPath));
      if (answer.frames.length) selectPath([...branchPath, 0]); else addFrame(branchPath, 0);
    }, "text-button", { disabled: !branchPath }),
    button("+ Фрейм", () => addFrame(branchPath, answer.frames.length), "text-button", { disabled: !branchPath, style: "margin-left: 15px;" })));
  return card;
}

function renderPreview() {
  const { steps, finalStats } = buildRoute(chapter, catalog, selection.path, previewChoices);
  route = steps;
  previewIndex = selection.path ? route.findIndex(event => pathKey(event.path) === pathKey(selection.path)) : -1;
  const frame = selectedFrame();
  currentPreview = previewIndex >= 0 ? route[previewIndex] : frame ? {
    frame, portrait: frame.characterId && !frame.hideCharacters ? frame : null, backgroundId: frame.backgroundId || catalog.initialBackgroundId,
    stats: {}, epigraph: false
  } : null;
  const overlay = $("preview-overlay");
  overlay.replaceChildren();
  overlay.className = "scene-overlay";
  $("preview-stats").replaceChildren();
  $("preview-back").disabled = !previewEnded && previewIndex <= 0;
  $("preview-next").disabled = previewEnded || previewIndex < 0 || previewIndex === route.length - 1 || frame?.type === "ChooseOptions";
  $("preview-context").textContent = frame ? "Фрейм " + displayNumber(frame) + " · " + shortType(frame.type) : "Выберите фрейм";
  if (!currentPreview) {
    setImage($("preview-background"), null); setImage($("preview-portrait"), null);
    return;
  }
  const background = catalog.backgrounds.find(item => item.id === currentPreview.backgroundId);
  setImage($("preview-background"), background?.image);
  for (const stat of catalog.stats) $("preview-stats").append(node("span", {}, stat.name + " ",
    node("strong", {}, (previewEnded ? finalStats : currentPreview.stats)[stat.id] || 0)));
  if (previewEnded) {
    $("preview-context").textContent = "Конец главы";
    overlay.classList.add("title");
    overlay.append(node("div", { className: "chapter-preview-title" }, "Конец главы"));
    setImage($("preview-portrait"), null);
    return;
  }
  const portrait = currentPreview.portrait;
  const character = catalog.characters.find(item => item.id === portrait?.characterId);
  const pose = character?.poses.find(item => item.clothes === portrait?.clothes && item.emotion === portrait?.emotion);
  $("preview-portrait").className = "portrait " + (portrait?.side === "Right" ? "right" : "left");
  setImage($("preview-portrait"), pose?.image);

  if (currentPreview.epigraph) {
    overlay.classList.add("epigraph");
    setImage($("preview-portrait"), null);
  } else if (frame.type === "MiddleText") overlay.classList.add("narration");
  else if (frame.type === "ChooseOptions") overlay.classList.add("choice");

  if (frame.type === "CharacterText" && !currentPreview.epigraph && character)
    overlay.append(node("div", { className: "speaker " + (frame.side === "Right" ? "right" : "left") }, character.name));
  if (frame.type !== "Cutscene" || currentPreview.epigraph) {
    const box = node("div", { className: "dialogue-box" }, frame.text || "…");
    if (frame.text.length > 420) box.style.fontSize = "3.4cqw";
    overlay.append(box);
  }

  if (frame.type === "ChooseOptions" && !currentPreview.epigraph) {
    const choices = node("div", { className: "options-preview" });
    frame.answers.forEach((answer, index) => choices.append(button(answer.text || "Вариант " + (index + 1), () => {
      if (!selection.path || previewIndex < 0) return;
      previewChoices.set(pathKey(selection.path), index);
      const { steps: nextRoute } = buildRoute(chapter, catalog, selection.path, previewChoices);
      const currentIndex = nextRoute.findIndex(event => pathKey(event.path) === pathKey(selection.path));
      if (nextRoute[currentIndex + 1]) selectPath(nextRoute[currentIndex + 1].path);
      else { previewEnded = true; renderPreview(); }
    }, "option-preview", { disabled: previewIndex < 0 || !canChoose(answer, currentPreview.stats) })));
    overlay.append(choices);
  }
}

function renderValidation() {
  validationErrors = validateDocument(chapter, catalog);
  const container = $("validation");
  const scroll = container.scrollTop;
  container.replaceChildren();
  container.hidden = validationErrors.length === 0;
  if (!validationErrors.length) return;
  container.append(node("p", {}, node("strong", {}, "Перед экспортом исправьте " + validationErrors.length + " замечаний.")));
  const map = frameMap(chapter);
  for (const error of validationErrors) {
    const frame = map.get(error.frameId);
    const link = frame ? button("Фрейм " + displayNumber(frame), () => navigateToFrame(frame.id), "validation-link") : null;
    container.append(node("p", {}, link, frame ? " — " : "", error.message));
  }
  container.scrollTop = scroll;
}

function saveChapterFile(extension = ".json") {
  const blob = new Blob([JSON.stringify(chapter, null, 2)], { type: "application/json;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const name = (chapter.chapterTitle || "chapter").replace(/[<>:"/\\|?*\x00-\x1f]/g, "_");
  const link = node("a", { href: url, download: name + extension });
  document.body.append(link); link.click(); link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function downloadChapter() {
  renderValidation();
  if (validationErrors.length) {
    showToast("Исправьте ошибки сценария перед экспортом.");
    $("validation").scrollIntoView({ block: "nearest" });
    return;
  }
  saveChapterFile();
  hasEdits = false;
  storeDraft();
  showToast("JSON главы готов для импорта в Unity.");
}

function canReplaceDraft() {
  return !hasEdits || window.confirm("Заменить текущий черновик? При необходимости сначала экспортируйте его в JSON.");
}

function setChapter(document, edited = false) {
  chapter = document; hasEdits = edited;
  collapsedChoices = new Set(); expandedBranches = new Set(); previewChoices = new Map();
  selectFirst();
  storeDraft();
}

function showClearDialog() {
  $("clear-description").textContent = `Текущая глава (${framesLabel(chapter.frames.length)}) будет полностью очищена. Удалятся все фреймы, ветки, текст и настройки. Восстановить их можно из сохранённого JSON.`;
  $("clear-save-status").textContent = "Сохрани главу перед очисткой, если она ещё понадобится.";
  $("clear-dialog").showModal();
}

function showChapterDialog(mode) {
  if (mode === "new" && !canReplaceDraft()) return;
  dialogMode = mode;
  $("dialog-title").textContent = mode === "new" ? "Новая глава" : "Настройки главы";
  $("dialog-story").value = chapter.storyTitle || "";
  $("dialog-number").value = mode === "new" ? Math.max(1, (chapter.chapterNumber || 0) + 1) : chapter.chapterNumber || 1;
  $("dialog-chapter").value = mode === "new" ? "" : chapter.chapterTitle || "";
  $("dialog-use-lead").checked = mode === "edit" && chapter.useFirstFrameAsEpigraph;
  $("dialog-epigraph").value = mode === "edit" ? chapter.epigraph || "" : "";
  $("dialog-epigraph").disabled = $("dialog-use-lead").checked;
  $("chapter-dialog").showModal();
}

async function loadFiles() {
  try {
    const savedCatalog = localStorage.getItem(CATALOG_KEY);
    if (savedCatalog) catalog = readCatalog(JSON.parse(savedCatalog));
    else catalog = readCatalog(await fetch("catalog.json", { cache: "no-store" }).then(response => {
      if (!response.ok) throw new Error("Каталог не найден.");
      return response.json();
    }));
  } catch {
    catalog = emptyCatalog;
    showToast("Загрузите каталог ресурсов, экспортированный из Unity.");
  }
  try {
    const saved = localStorage.getItem(DRAFT_KEY);
    if (saved) {
      const draft = JSON.parse(saved);
      setChapter(readDocument(draft.chapter), Boolean(draft.hasEdits));
      return;
    }
  } catch { showToast("Не удалось восстановить прошлый черновик."); }
  try {
    setChapter(readDocument(await fetch("example.json").then(response => {
      if (!response.ok) throw new Error();
      return response.json();
    })));
  } catch { setChapter(newDocument()); }
}

$("add-frame").addEventListener("click", () => {
  if (!chapter) return;
  if (selection.path) addFrame(selection.path.slice(0, -1), selection.path.at(-1) + 1);
  else addFrame([], chapter.mainFrames.length);
});
$("chapter-heading").addEventListener("click", () => { if (chapter) showChapterDialog("edit"); });
$("new-button").addEventListener("click", () => { if (chapter) showChapterDialog("new"); });
$("clear-button").addEventListener("click", () => { if (chapter) showClearDialog(); });
$("clear-cancel").addEventListener("click", () => $("clear-dialog").close());
$("clear-save").addEventListener("click", () => {
  renderValidation();
  const hasErrors = validationErrors.length > 0;
  try {
    saveChapterFile(hasErrors ? ".draft.json" : ".json");
    $("clear-save-status").textContent = hasErrors
      ? "Черновик подготовлен к скачиванию. Его можно открыть в редакторе и исправить замечания. Проверь сохранение файла перед очисткой."
      : "JSON подготовлен к скачиванию. Проверь сохранение файла перед очисткой.";
  } catch {
    $("clear-save-status").textContent = "Не удалось подготовить JSON. Повтори сохранение или отмени очистку.";
  }
});
$("clear-confirm").addEventListener("click", () => {
  $("clear-dialog").close();
  setChapter(newDocument({ empty: true }));
  $("frame-editor").scrollTop = 0;
  showToast("Глава очищена.");
});
$("dialog-use-lead").addEventListener("change", () => { $("dialog-epigraph").disabled = $("dialog-use-lead").checked; });
$("dialog-cancel").addEventListener("click", () => $("chapter-dialog").close());
$("chapter-form").addEventListener("submit", event => {
  event.preventDefault();
  const target = dialogMode === "new" ? newDocument() : chapter;
  target.storyTitle = $("dialog-story").value.trim();
  target.chapterTitle = $("dialog-chapter").value.trim();
  target.chapterNumber = Math.max(1, Math.trunc(Number($("dialog-number").value)) || 1);
  target.epigraph = $("dialog-epigraph").value;
  target.useFirstFrameAsEpigraph = $("dialog-use-lead").checked;
  $("chapter-dialog").close();
  if (dialogMode === "new") setChapter(target, true);
  else changed({ editor: true });
});
$("open-button").addEventListener("click", () => $("chapter-file").click());
$("catalog-button").addEventListener("click", () => $("catalog-file").click());
$("chapter-file").addEventListener("change", async event => {
  const file = event.target.files[0]; event.target.value = "";
  if (!file) return;
  try {
    const imported = readDocument(JSON.parse(await file.text()));
    if (canReplaceDraft()) setChapter(imported);
  } catch (error) { showToast("Не удалось открыть главу. " + error.message); }
});
$("catalog-file").addEventListener("change", async event => {
  const file = event.target.files[0]; event.target.value = "";
  if (!file) return;
  try {
    catalog = readCatalog(JSON.parse(await file.text()));
    try { localStorage.setItem(CATALOG_KEY, JSON.stringify(catalog)); }
    catch { showToast("Каталог загружен для этой сессии. После перезапуска загрузите его снова."); }
    if (chapter) renderAll();
  } catch (error) { showToast("Не удалось открыть каталог. " + error.message); }
});
$("export-button").addEventListener("click", () => { if (chapter) downloadChapter(); });
$("preview-back").addEventListener("click", () => {
  if (previewEnded) { previewEnded = false; renderPreview(); }
  else if (previewIndex > 0) selectPath(route[previewIndex - 1].path);
});
$("preview-next").addEventListener("click", () => { if (previewIndex >= 0 && route[previewIndex + 1]) selectPath(route[previewIndex + 1].path); });
$("reset-preview").addEventListener("click", () => { previewChoices.clear(); selectFirst(); });
window.addEventListener("pagehide", () => { if (chapter) storeDraft(); });

loadFiles().catch(error => showToast(error.message));
