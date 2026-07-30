import type { PartyKind, PartyRole } from './partiesApi';

export const PARTY_KIND_LABELS: Record<PartyKind, string> = {
  Person: 'Gerçek Kişi',
  Organization: 'Tüzel Kişi',
};

export const PARTY_ROLE_LABELS: Record<PartyRole, string> = {
  Customer: 'Müşteri',
  Supplier: 'Tedarikçi',
  Subcontractor: 'Taşeron',
  Other: 'Diğer',
};

export function hasSupplierStatementRole(roles: readonly PartyRole[]): boolean {
  return roles.includes('Supplier') || roles.includes('Subcontractor');
}
