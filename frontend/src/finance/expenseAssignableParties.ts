import type { Party } from '../parties/partiesApi';
import { PARTY_ROLE_LABELS } from '../parties/partyLabels';

/**
 * Active parties eligible for expense supplier selection / filtering:
 * Supplier or Subcontractor roles, de-duplicated when a party holds both.
 */
export function mergeAssignableExpenseParties(
  suppliers: readonly Party[] | undefined,
  subcontractors: readonly Party[] | undefined,
): Party[] {
  const byId = new Map<string, Party>();

  for (const party of [...(suppliers ?? []), ...(subcontractors ?? [])]) {
    if (!party.isArchived) {
      byId.set(party.id, party);
    }
  }

  return [...byId.values()].sort((left, right) =>
    left.displayName.localeCompare(right.displayName, 'tr'),
  );
}

export function expensePartyOptionLabel(party: Party): string {
  const roles = party.roles.map((role) => PARTY_ROLE_LABELS[role]).join(', ');

  return roles === '' ? party.displayName : `${party.displayName} (${roles})`;
}
