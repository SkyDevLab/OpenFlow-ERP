import { AccountTreeNodeDto } from '../../api/accountingApi';

export interface AccountTreeRow {
  node: AccountTreeNodeDto;
  depth: number;
}

function matches(node: AccountTreeNodeDto, term: string): boolean {
  return node.code.toLowerCase().includes(term) || node.name.toLowerCase().includes(term);
}

/** Keeps nodes that match (or have matching descendants) so ancestors stay visible. */
export function filterAccountTree(
  nodes: AccountTreeNodeDto[],
  predicate: (node: AccountTreeNodeDto) => boolean,
  search = ''
): AccountTreeNodeDto[] {
  const term = search.trim().toLowerCase();
  const result: AccountTreeNodeDto[] = [];
  for (const node of nodes) {
    const children = filterAccountTree(node.children, predicate, search);
    const selfMatches = predicate(node) && (term === '' || matches(node, term));
    if (selfMatches || children.length > 0) {
      result.push({ ...node, children });
    }
  }
  return result;
}

/** Flattens the tree into display rows, skipping children of collapsed nodes. */
export function flattenAccountTree(
  nodes: AccountTreeNodeDto[],
  collapsed: ReadonlySet<string>,
  depth = 0
): AccountTreeRow[] {
  const rows: AccountTreeRow[] = [];
  for (const node of nodes) {
    rows.push({ node, depth });
    if (node.children.length > 0 && !collapsed.has(node.id)) {
      rows.push(...flattenAccountTree(node.children, collapsed, depth + 1));
    }
  }
  return rows;
}

export function flattenAll(nodes: AccountTreeNodeDto[]): AccountTreeNodeDto[] {
  return nodes.flatMap((n) => [n, ...flattenAll(n.children)]);
}

/** Ids of an account and all of its descendants (invalid parents when editing). */
export function collectDescendantIds(node: AccountTreeNodeDto): Set<string> {
  const ids = new Set<string>([node.id]);
  for (const child of node.children) {
    collectDescendantIds(child).forEach((id) => ids.add(id));
  }
  return ids;
}
