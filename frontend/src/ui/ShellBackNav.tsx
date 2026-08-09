import { usePageBack } from '../app/backTarget';
import BackLink from './BackLink';

interface ShellBackNavProps {
  /** Shown when this route has nowhere to go back to — the list/workspace title. */
  readonly title: string;
}

/**
 * The left side of the sticky topbar: either the compact way back, or the page
 * title on routes the menu reaches directly.
 *
 * Deep pages replace the chrome title with the back control (never both), so the
 * topbar stays one row and the page's own `PageHeader` keeps the real heading.
 */
export default function ShellBackNav({ title }: ShellBackNavProps) {
  const back = usePageBack();

  if (back === null) {
    return (
      <h1 className="truncate text-base font-semibold text-neutral-900">{title}</h1>
    );
  }

  return <BackLink to={back.to}>{back.label}</BackLink>;
}
