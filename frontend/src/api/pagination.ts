/** One page of a list endpoint, mirroring the API's `PagedResult<T>`. */
export interface PagedResult<TItem> {
  readonly items: readonly TItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly totalPages: number;
}

export const DEFAULT_PAGE_SIZE = 20;
