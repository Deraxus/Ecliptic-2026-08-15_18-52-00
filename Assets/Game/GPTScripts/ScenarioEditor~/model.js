export const TYPES = {
  MiddleText: "Авторский текст",
  CharacterText: "Реплика персонажа",
  ChooseOptions: "Выбор",
  Cutscene: "Кат-сцена"
};
export const CLOTHES = {
  BaseClothes: "Базовая", SetOfClothes1: "Комплект 1", SetOfClothes2: "Комплект 2", SetOfClothes3: "Комплект 3"
};
export const EMOTIONS = { Idle: "Нейтральная", Happy: "Радость", Angry: "Злость", Sad: "Грусть", Amazed: "Удивление" };
export const SIDES = { AllSides: "Все", Left: "Слева", Centre: "По центру", Right: "Справа" };

export function newFrame(type = "MiddleText") {
  const suffix = typeof crypto !== "undefined" && crypto.randomUUID
    ? crypto.randomUUID() : Date.now().toString(36) + "-" + Math.random().toString(36).slice(2);
  return {
    id: "frame-" + suffix, type, text: "", changeBackground: false, backgroundId: "", characterId: "",
    side: "Left", clothes: "BaseClothes", emotion: "Idle", hideCharacters: type === "MiddleText", answers: []
  };
}

export function newAnswer() { return { text: "", requirements: [], changes: [], frames: [] }; }

export function newDocument({ empty = false } = {}) {
  const frames = empty ? [] : [newFrame()];
  return {
    schemaVersion: 1, storyId: "", storyTitle: "", chapterId: "", chapterTitle: "", chapterNumber: 1,
    epigraph: "", useFirstFrameAsEpigraph: false, mainFrames: frames.map(frame => frame.id), frames
  };
}

export function readDocument(value) {
  if (!value || value.schemaVersion !== 1 || !Array.isArray(value.frames) || !Array.isArray(value.mainFrames))
    throw new Error("Нужен JSON главы Ecliptic версии 1 с массивами frames и mainFrames.");
  if (value.frames.some(frame => !frame || typeof frame !== "object" || typeof frame.id !== "string" ||
    typeof frame.type !== "string" || typeof frame.text !== "string" || !Array.isArray(frame.answers) ||
    frame.answers.some(answer => !answer || typeof answer.text !== "string" || !Array.isArray(answer.frames) ||
      !Array.isArray(answer.requirements) || !Array.isArray(answer.changes) ||
      [...answer.requirements, ...answer.changes].some(rule => !rule || typeof rule.statId !== "string"))))
    throw new Error("В файле есть фреймы, ответы или характеристики с неверной структурой.");
  return value;
}

export function readCatalog(value) {
  if (!value || value.schemaVersion !== 1 || !Array.isArray(value.characters) ||
      !Array.isArray(value.backgrounds) || !Array.isArray(value.stats) ||
      [...value.characters, ...value.backgrounds, ...value.stats].some(item => !item ||
        typeof item.id !== "string" || typeof item.name !== "string") ||
      value.characters.some(character => !Array.isArray(character.poses) ||
        character.poses.some(pose => !pose || typeof pose.clothes !== "string" || typeof pose.emotion !== "string")))
    throw new Error("Нужен каталог ресурсов Unity версии 1.");
  return value;
}

export function frameMap(document) { return new Map(document.frames.map(frame => [frame.id, frame])); }
export function pathKey(path) { return path.join("/"); }

export function sequenceAt(document, prefix, map = frameMap(document)) {
  let sequence = document.mainFrames;
  for (let i = 0; i < prefix.length; i += 2) {
    const frame = map.get(sequence?.[prefix[i]]);
    sequence = frame?.answers?.[prefix[i + 1]]?.frames;
    if (!sequence) return null;
  }
  return sequence;
}

export function frameAt(document, path, map = frameMap(document)) {
  if (!path?.length) return null;
  const sequence = sequenceAt(document, path.slice(0, -1), map);
  return map.get(sequence?.[path.at(-1)]) || null;
}

export function findFramePath(document, targetId) {
  const map = frameMap(document);
  const visited = new Set();

  function search(ids, prefix) {
    for (const [index, id] of ids.entries()) {
      const frame = map.get(id);
      if (!frame || visited.has(id)) continue;
      const path = [...prefix, index];
      if (id === targetId) return path;
      visited.add(id);
      if (frame.type !== "ChooseOptions") continue;
      for (const [answerIndex, answer] of frame.answers.entries()) {
        const found = search(answer.frames, [...path, answerIndex]);
        if (found) return found;
      }
    }
    return null;
  }

  return search(document.mainFrames, []);
}

export function referencedIds(document) {
  return new Set([...document.mainFrames, ...document.frames.flatMap(frame => frame.answers.flatMap(answer => answer.frames))]);
}

export function validateDocument(document, catalog) {
  const errors = [];
  const map = new Map();
  const characters = new Map(catalog.characters.map(character => [character.id, character]));
  const backgrounds = new Set(catalog.backgrounds.map(item => item.id));
  const stats = new Set(catalog.stats.map(item => item.id));
  const add = (frame, message) => errors.push({ frameId: frame?.id || "", message });
  if (!document.mainFrames.length) add(null, "Добавьте хотя бы один фрейм в основную линию.");
  if (document.useFirstFrameAsEpigraph && document.mainFrames.length < 2)
    add(null, "После эпиграфа должен быть хотя бы один игровой фрейм.");
  document.frames.forEach((frame, index) => {
    if (!frame.id.trim() || map.has(frame.id)) add(frame, "Фрейм " + (index + 1) + " имеет пустой или повторный ID.");
    map.set(frame.id, frame);
  });
  function checkSequence(sequence, owner) {
    for (const id of sequence) if (!map.has(id)) add(owner, "Ссылка на отсутствующий фрейм: " + id);
  }
  checkSequence(document.mainFrames, null);
  for (const frame of document.frames) {
    if (!Object.hasOwn(TYPES, frame.type)) add(frame, "Неизвестный тип фрейма.");
    if (!Object.hasOwn(SIDES, frame.side) || !Object.hasOwn(CLOTHES, frame.clothes) || !Object.hasOwn(EMOTIONS, frame.emotion))
      add(frame, "Неподдерживаемая позиция, одежда или эмоция.");
    if ((frame.backgroundId || frame.changeBackground) && !backgrounds.has(frame.backgroundId))
      add(frame, "Выберите доступный фон из каталога.");
    const character = characters.get(frame.characterId);
    if (frame.characterId && !character) add(frame, "Персонаж отсутствует в каталоге Unity.");
    if (frame.type === "CharacterText" || frame.type === "ChooseOptions") {
      if (!character) add(frame, "Выберите персонажа для этого фрейма.");
      else if (!character.poses.some(pose => pose.clothes === frame.clothes && pose.emotion === frame.emotion))
        add(frame, "Для этой одежды и эмоции нет спрайта.");
      if (frame.side !== "Left" && frame.side !== "Right") add(frame, "Для реплики выберите левую или правую позицию.");
    }
    if (frame.type === "ChooseOptions" && (!frame.answers.length || frame.answers.some(answer => !answer.text.trim())))
      add(frame, "Укажите хотя бы один вариант ответа. Каждый вариант должен иметь текст.");
    for (const answer of frame.answers) {
      checkSequence(answer.frames, frame);
      for (const rule of [...answer.requirements, ...answer.changes]) {
        if (!stats.has(rule.statId)) add(frame, "Выберите характеристику из каталога Unity.");
        if (!Number.isInteger(rule.amount) || rule.amount < -2147483648 || rule.amount > 2147483647)
          add(frame, "Значение характеристики должно быть целым числом.");
      }
    }
  }
  if (document.useFirstFrameAsEpigraph && map.get(document.mainFrames[0])?.type === "ChooseOptions")
    add(map.get(document.mainFrames[0]), "Эпиграф не может быть развилкой.");

  const states = new Map();
  for (const frame of document.frames) {
    if (states.has(frame.id)) continue;
    const stack = [[frame.id, false]];
    while (stack.length) {
      const [id, exiting] = stack.pop();
      if (exiting) { states.set(id, 2); continue; }
      if (states.get(id) === 1) {
        add(map.get(id), "В сюжетной ветке есть цикл.");
        continue;
      }
      if (states.get(id) === 2 || !map.has(id)) continue;
      states.set(id, 1);
      stack.push([id, true]);
      const item = map.get(id);
      if (item.type === "ChooseOptions")
        for (const answer of item.answers) for (const child of answer.frames) stack.push([child, false]);
    }
  }
  if (!errors.length) {
    for (const id of blockedChoices(document, map))
      add(map.get(id), "На достижимом маршруте все ответы недоступны. Проверьте условия или добавьте свободный вариант.");
  }
  return errors;
}

export function canChoose(answer, stats) {
  return answer.requirements.every(rule => (stats[rule.statId] || 0) >= rule.amount);
}

function applyChanges(stats, changes) {
  // Match Unity's unchecked Int32 addition for extreme stat values.
  for (const change of changes)
    stats[change.statId] = ((stats[change.statId] || 0) + change.amount) | 0;
}

function blockedChoices(document, map) {
  const relevantStats = [...new Set(document.frames.flatMap(frame => frame.type === "ChooseOptions"
    ? frame.answers.flatMap(answer => answer.requirements.map(rule => rule.statId)) : []))];
  if (!relevantStats.length) return [];
  const relevant = new Set(relevantStats);
  const pending = [{ ids: document.mainFrames.slice(document.useFirstFrameAsEpigraph ? 1 : 0), stats: {} }];
  const seen = new Set(), blocked = new Set();
  // A chapter can contain exponentially many stat states. Stop after a bounded number of distinct states.
  while (pending.length && seen.size < 20000) {
    const { ids, stats } = pending.pop();
    const index = ids.findIndex(id => map.get(id).type === "ChooseOptions");
    if (index < 0) continue;
    const key = JSON.stringify([ids.slice(index), relevantStats.map(id => stats[id] || 0)]);
    if (seen.has(key)) continue;
    seen.add(key);
    const frame = map.get(ids[index]);
    const available = frame.answers.filter(answer => canChoose(answer, stats));
    if (!available.length) blocked.add(frame.id);
    const rest = ids.slice(index + 1);
    for (const answer of available.reverse()) {
      const next = { ...stats };
      applyChanges(next, answer.changes.filter(change => relevant.has(change.statId)));
      pending.push({ ids: [...answer.frames, ...rest], stats: next });
    }
  }
  return blocked;
}

// Each occurrence has a path from the main sequence, so shared frames and nested choices keep their context.
export function buildRoute(document, catalog, selectedPath = null, choices = new Map()) {
  const map = frameMap(document);
  const route = [];
  const forced = new Map();
  if (selectedPath)
    for (let i = 0; i + 2 < selectedPath.length; i += 2)
      forced.set(pathKey(selectedPath.slice(0, i + 1)), selectedPath[i + 1]);
  const stats = Object.fromEntries(catalog.stats.map(stat => [stat.id, 0]));
  let backgroundId = catalog.initialBackgroundId || "";
  let portrait = null;
  const ancestry = new Set();
  const sequences = [{ ids: document.mainFrames, prefix: [], index: 0, owner: null }];
  while (sequences.length && route.length < 100000) {
    const sequence = sequences.at(-1);
    if (sequence.index >= sequence.ids.length) {
      if (sequence.owner != null) ancestry.delete(sequence.owner);
      sequences.pop();
      continue;
    }
    const index = sequence.index++;
    const frame = map.get(sequence.ids[index]);
    if (!frame || ancestry.has(frame.id)) continue;
    const path = [...sequence.prefix, index];
    const epigraph = document.useFirstFrameAsEpigraph && path.length === 1 && index === 0;
    if (!epigraph) {
      if (frame.changeBackground) backgroundId = frame.backgroundId;
      if (frame.hideCharacters) portrait = null;
      else if (frame.type === "CharacterText" || frame.type === "ChooseOptions")
        portrait = { characterId: frame.characterId, clothes: frame.clothes, emotion: frame.emotion, side: frame.side };
    }
    route.push({ path, frame, backgroundId, portrait, stats: { ...stats }, epigraph });
    if (epigraph || frame.type !== "ChooseOptions" || frame.answers.length === 0) continue;
    const key = pathKey(path);
    const preferred = choices.get(key);
    const answerIndex = forced.get(key) ?? (frame.answers[preferred] && canChoose(frame.answers[preferred], stats)
      ? preferred : frame.answers.findIndex(answer => canChoose(answer, stats)));
    if (answerIndex < 0) break;
    const answer = frame.answers[answerIndex];
    applyChanges(stats, answer.changes.filter(change => Object.hasOwn(stats, change.statId) && Number.isInteger(change.amount)));
    ancestry.add(frame.id);
    sequences.push({ ids: answer.frames, prefix: [...path, answerIndex], index: 0, owner: frame.id });
  }
  return { steps: route, finalStats: stats };
}
