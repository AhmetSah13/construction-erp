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

/** The customer receivable statement is offered only to a Cari that buys from us. */
export function hasCustomerStatementRole(roles: readonly PartyRole[]): boolean {
  return roles.includes('Customer');
}
