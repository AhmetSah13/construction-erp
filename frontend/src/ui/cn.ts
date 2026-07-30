/**
 * Joins class names, dropping anything falsy.
 *
 * Deliberately not a Tailwind class *merger*: a merger exists to let a caller
 * override a component's own utilities, which is how component APIs drift into
 * arbitrary values. Here the variant decides the look, and `className` only
 * adds layout concerns (margins, widths, grid placement) the parent owns.
 */
export function cn(...values: readonly (string | false | null | undefined)[]): string {
  return values.filter(Boolean).join(' ');
}
