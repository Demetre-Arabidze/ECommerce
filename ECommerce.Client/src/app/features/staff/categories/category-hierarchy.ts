import { CategoryDto } from '../../categories/categories-api';

export function categoryRows(categories: readonly CategoryDto[]) {
  const byId = new Map(categories.map((category) => [category.id, category]));
  const children = new Map<number | null, CategoryDto[]>();
  const sorted = [...byId.values()].sort((a, b) => a.name.localeCompare(b.name) || a.id - b.id);
  for (const category of sorted) {
    const parent =
      category.parentId !== null && byId.has(category.parentId) ? category.parentId : null;
    const siblings = children.get(parent) ?? [];
    siblings.push(category);
    children.set(parent, siblings);
  }

  const visited = new Set<number>();
  const rows: {
    category: CategoryDto;
    depth: number;
    parentName: string | null;
    detached: boolean;
  }[] = [];
  function append(roots: readonly CategoryDto[], detached: boolean) {
    const stack = roots.map((category) => ({ category, depth: 0 })).reverse();
    while (stack.length) {
      const { category, depth } = stack.pop()!;
      if (visited.has(category.id)) continue;
      visited.add(category.id);
      const parent = category.parentId === null ? null : byId.get(category.parentId);
      rows.push({
        category,
        depth,
        parentName: parent?.name ?? null,
        detached: detached || parent === undefined,
      });
      for (const child of [...(children.get(category.id) ?? [])].reverse()) {
        stack.push({ category: child, depth: depth + 1 });
      }
    }
  }

  append(children.get(null) ?? [], false);
  for (const category of sorted) {
    if (!visited.has(category.id)) append([category], true);
  }
  return rows;
}

export function availableParents(categories: readonly CategoryDto[], editedId: number | null) {
  const byId = new Map(categories.map((category) => [category.id, category]));
  return categories.filter((category) => {
    const visited = new Set<number>();
    let current: CategoryDto | undefined = category;
    while (current) {
      if (current.id === editedId || visited.has(current.id)) return false;
      if (current.parentId === null) return true;
      visited.add(current.id);
      current = byId.get(current.parentId);
    }
    return false;
  });
}
