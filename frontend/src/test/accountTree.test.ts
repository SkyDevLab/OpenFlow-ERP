import { describe, expect, it } from 'vitest';
import { AccountTreeNodeDto } from '../api/accountingApi';
import {
  collectDescendantIds,
  filterAccountTree,
  flattenAccountTree,
  flattenAll
} from '../features/accounting/accountTree';

function node(id: string, code: string, children: AccountTreeNodeDto[] = [], isActive = true): AccountTreeNodeDto {
  return {
    id,
    code,
    name: `Account ${code}`,
    description: null,
    type: 'Asset',
    normalBalance: 'Debit',
    parentAccountId: null,
    isActive,
    isControlAccount: false,
    controlAccountType: null,
    isPostable: children.length === 0,
    hasChildren: children.length > 0,
    children
  };
}

const tree = [
  node('1', '1000', [node('2', '1100', [node('3', '1110')]), node('4', '1200', [], false)]),
  node('5', '2000')
];

describe('account tree helpers', () => {
  it('flattens with depth and honours collapsed nodes', () => {
    const rows = flattenAccountTree(tree, new Set());
    expect(rows.map((r) => `${r.depth}:${r.node.code}`)).toEqual([
      '0:1000', '1:1100', '2:1110', '1:1200', '0:2000'
    ]);
    const collapsed = flattenAccountTree(tree, new Set(['1']));
    expect(collapsed.map((r) => r.node.code)).toEqual(['1000', '2000']);
  });

  it('keeps ancestors of matches when filtering', () => {
    const filtered = filterAccountTree(tree, () => true, '1110');
    expect(flattenAll(filtered).map((n) => n.code)).toEqual(['1000', '1100', '1110']);
    const inactive = filterAccountTree(tree, (n) => !n.isActive);
    expect(flattenAll(inactive).map((n) => n.code)).toEqual(['1000', '1200']);
  });

  it('collects descendant ids to block cyclic parents', () => {
    expect([...collectDescendantIds(tree[0])].sort()).toEqual(['1', '2', '3', '4']);
  });
});
