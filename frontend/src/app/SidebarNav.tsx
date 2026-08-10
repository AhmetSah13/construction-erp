import { ChevronDown, HardHat } from 'lucide-react';
import { useId, useState } from 'react';
import { NavLink, useLocation } from 'react-router-dom';

import { cn } from '../ui/cn';
import {
  activeGroupTitleFor,
  groupHoldsPath,
  landingHoldsPath,
  NAVIGATION,
  setupHoldsPath,
  type NavigationGroup,
  type NavigationItem,
} from './navigation';

/* ---------------------------------------------------------------------------
   The menu's visual language.

   Every row in the sidebar — link, module, setup toggle — is built from `ROW`
   plus exactly one state class. Each state names its own background, because
   `cn` joins classes rather than merging them: two background utilities on one
   element would leave the winner to stylesheet order rather than to intent.

   `border-0` and an explicit background are not decoration. `App.css` styles
   the bare `button` element for the pages that predate the design system, and
   that rule paints a white surface with a light border — which is how a module
   row ends up looking like a disabled control on a near-black sidebar unless it
   opts out here.
   --------------------------------------------------------------------------- */

const ROW =
  'focus-ring-inset group relative flex w-full items-center gap-3 rounded-md border-0 ' +
  'px-2.5 py-2 text-left text-sm font-medium transition-colors';

/**
 * The same row, with its padding handed to the controls inside it.
 *
 * A module that owns a workspace is two controls on one line — a link to the
 * place and a toggle for the screens under it — so the padding has to belong to
 * each of them rather than to the row, or half the row would not be clickable.
 */
const ROW_SPLIT =
  'group relative flex w-full items-center rounded-md text-left text-sm font-medium transition-colors';

/** The reader is on this exact page. The strongest state in the menu. */
const ROW_CURRENT = 'bg-accent-600/20 text-neutral-0';

/** An open module, or a closed one holding the current page. Lifted, not loud. */
const ROW_HELD = 'bg-white/10 text-neutral-0';

const ROW_RESTING = 'bg-transparent text-neutral-300 hover:bg-white/5 hover:text-neutral-0';

interface SidebarNavProps {
  /** Icon-only rail. Never set in the drawer, where there is room for the labels. */
  readonly collapsed?: boolean;
  /** Called after a link is followed, so the mobile drawer can close itself. */
  readonly onNavigate?: () => void;
  /** Opens the rail back up, so a module can be reached without hunting for the toggle. */
  readonly onExpand?: () => void;
}

/** A disclosure the reader operated by hand, remembered only for that page. */
interface Override {
  readonly pathname: string;
  readonly title: string | null;
}

/**
 * The main menu itself, without the frame around it. The desktop sidebar and the
 * mobile drawer both render this, so a route added to `NAVIGATION` appears in
 * both without further work.
 *
 * A named group is a module that opens and closes, and only one is open at a
 * time. Closed, the menu is the seven parts of the business on one screen —
 * short enough to read rather than scan — and the module the reader is inside
 * opens itself, so the current page is never hidden behind a collapsed row.
 */
export default function SidebarNav({ collapsed = false, onNavigate, onExpand }: SidebarNavProps) {
  const { pathname } = useLocation();
  const activeTitle = activeGroupTitleFor(pathname);

  // Which module is open is normally just "the one you are in", so it is derived
  // rather than stored. Opening another by hand overrides that, but only while
  // the reader stays put: keying the override to the page it was made on means
  // the next navigation hands the menu back to the module it lands in, with no
  // effect needed to resynchronise the two.
  const [override, setOverride] = useState<Override | null>(null);
  const openTitle =
    override !== null && override.pathname === pathname ? override.title : activeTitle;

  return (
    <nav
      className={cn('flex flex-col gap-1 py-3', collapsed ? 'px-2' : 'px-3')}
      aria-label="Ana menü"
    >
      {NAVIGATION.map((group, index) =>
        group.title === null || group.icon === undefined ? (
          // Standalone destinations: one click, never behind a disclosure.
          <div key={`group-${index}`} className="flex flex-col gap-0.5">
            {group.items.map((item) => (
              <NavItemLink
                key={item.to}
                item={item}
                collapsed={collapsed}
                onNavigate={onNavigate}
              />
            ))}
          </div>
        ) : collapsed ? (
          <ModuleRailButton
            key={group.title}
            group={group}
            pathname={pathname}
            onOpen={() => {
              // Open the rail *and* the module, so one click on an icon lands
              // the reader somewhere they can read rather than somewhere they
              // have to decode.
              setOverride({ pathname, title: group.title });
              onExpand?.();
            }}
          />
        ) : (
          <ModuleGroup
            key={group.title}
            group={group}
            pathname={pathname}
            open={openTitle === group.title}
            onToggle={() =>
              setOverride({
                pathname,
                title: openTitle === group.title ? null : group.title,
              })
            }
            {...(onNavigate !== undefined && { onNavigate })}
          />
        ),
      )}
    </nav>
  );
}

interface ModuleRailButtonProps {
  readonly group: NavigationGroup;
  readonly pathname: string;
  readonly onOpen: () => void;
}

/**
 * A module in the icon rail.
 *
 * The rail deliberately stops at the seven top-level parts. Showing every
 * screen as an unlabelled icon would turn the rail into a column of pictograms
 * nobody can tell apart — the opposite of what collapsing it is for.
 */
function ModuleRailButton({ group, pathname, onOpen }: ModuleRailButtonProps) {
  const holdsCurrentPage = groupHoldsPath(group, pathname);
  const Icon = group.icon!;

  return (
    <button
      type="button"
      onClick={onOpen}
      title={group.title!}
      className={cn(ROW, 'justify-center px-0', holdsCurrentPage ? ROW_HELD : ROW_RESTING)}
    >
      {holdsCurrentPage && (
        <span
          className="absolute inset-y-1 left-0 w-0.5 rounded-full bg-accent-400"
          aria-hidden="true"
        />
      )}

      <Icon
        className={cn('size-5 shrink-0', holdsCurrentPage && 'text-accent-300')}
        aria-hidden="true"
      />

      <span className="sr-only">{group.title}</span>
    </button>
  );
}

interface ModuleGroupProps {
  readonly group: NavigationGroup;
  readonly pathname: string;
  readonly open: boolean;
  readonly onToggle: () => void;
  readonly onNavigate?: (() => void) | undefined;
}

/** One collapsible module: a row that opens to reveal the screens inside it. */
function ModuleGroup({ group, pathname, open, onToggle, onNavigate }: ModuleGroupProps) {
  const panelId = useId();
  const holdsCurrentPage = groupHoldsPath(group, pathname);

  // Same rule as the modules above: open because you are in it, unless you said
  // otherwise on this page. A setup screen therefore can never be the active
  // page while its own section sits collapsed on top of it.
  const [setupOverride, setSetupOverride] = useState<Override | null>(null);
  const setupOpen =
    setupOverride !== null && setupOverride.pathname === pathname
      ? setupOverride.title !== null
      : setupHoldsPath(group, pathname);

  const Icon = group.icon!;
  const onLanding = landingHoldsPath(group, pathname);

  const marker = holdsCurrentPage && (
    <span
      className="absolute inset-y-1 left-0 w-0.5 rounded-full bg-accent-400"
      aria-hidden="true"
    />
  );

  const chevron = (
    <ChevronDown
      className={cn('size-4 shrink-0 text-neutral-400 transition-transform', open && 'rotate-180')}
      aria-hidden="true"
    />
  );

  return (
    <div className="flex flex-col gap-0.5">
      {group.landing === undefined ? (
        <button
          type="button"
          onClick={onToggle}
          aria-expanded={open}
          aria-controls={panelId}
          className={cn(ROW, open || holdsCurrentPage ? ROW_HELD : ROW_RESTING)}
        >
          {marker}

          <Icon
            className={cn('size-5 shrink-0', holdsCurrentPage && 'text-accent-300')}
            aria-hidden="true"
          />

          <span className="flex-1 truncate">{group.title}</span>

          {chevron}
        </button>
      ) : (
        // A module that owns a workspace: its name goes there, and the chevron
        // beside it is a control of its own. Two jobs that used to share one
        // button — "show me purchasing" and "list the screens in it" — and only
        // one of them changes the page.
        <div
          className={cn(
            ROW_SPLIT,
            onLanding ? ROW_CURRENT : open || holdsCurrentPage ? ROW_HELD : ROW_RESTING,
          )}
        >
          {marker}

          <NavLink
            to={group.landing}
            // A workspace whose address is also the prefix of its screens marks
            // itself current only on the workspace itself.
            end={group.landingEnd === true}
            onClick={onNavigate}
            // The row paints the state; the link inherits it, so hovering or
            // focusing either half lights the whole row rather than a patch of it.
            className="focus-ring-inset flex min-w-0 flex-1 items-center gap-3 rounded-md px-2.5 py-2 text-inherit no-underline"
          >
            <Icon
              className={cn('size-5 shrink-0', holdsCurrentPage && 'text-accent-300')}
              aria-hidden="true"
            />
            <span className="flex-1 truncate">{group.title}</span>
          </NavLink>

          <button
            type="button"
            onClick={onToggle}
            aria-expanded={open}
            aria-controls={panelId}
            // Named for what it does, so it is never confused with the link
            // beside it — which carries the module's name itself.
            aria-label={`${group.title!} alt menüsü`}
            className={cn(
              'focus-ring-inset inline-flex h-9 shrink-0 items-center rounded-md border-0',
              'bg-transparent px-2.5 text-inherit',
            )}
          >
            {chevron}
          </button>
        </div>
      )}

      {open && (
        <div
          id={panelId}
          // Indented against a rule: the screens inside read as part of the
          // module above them, not as more top-level menu entries.
          className="mt-0.5 mb-1 ml-5 flex flex-col gap-0.5 border-l border-border-inverse pl-2"
        >
          {group.items.map((item) => (
            <NavItemLink key={item.to} item={item} collapsed={false} onNavigate={onNavigate} />
          ))}

          {group.setup !== undefined && (
            <>
              <button
                type="button"
                onClick={() =>
                  setSetupOverride({ pathname, title: setupOpen ? null : group.setup!.title })
                }
                aria-expanded={setupOpen}
                className={cn(
                  'focus-ring-inset mt-0.5 flex w-full items-center gap-2 rounded-md border-0',
                  'bg-transparent px-2.5 py-1.5 text-left text-xs font-medium transition-colors',
                  'text-neutral-400 hover:bg-white/5 hover:text-neutral-200',
                )}
              >
                <ChevronDown
                  className={cn(
                    'size-3.5 shrink-0 transition-transform',
                    setupOpen && 'rotate-180',
                  )}
                  aria-hidden="true"
                />
                <span>{group.setup.title}</span>
              </button>

              {setupOpen &&
                group.setup.items.map((item) => (
                  <NavItemLink
                    key={item.to}
                    item={item}
                    collapsed={false}
                    onNavigate={onNavigate}
                  />
                ))}
            </>
          )}
        </div>
      )}
    </div>
  );
}

interface NavItemLinkProps {
  readonly item: NavigationItem;
  readonly collapsed: boolean;
  readonly onNavigate?: (() => void) | undefined;
}

/** A single destination in the main menu. Shared by daily and "Kurulum" items. */
function NavItemLink({ item, collapsed, onNavigate }: NavItemLinkProps) {
  return (
    <NavLink
      to={item.to}
      end={item.end}
      onClick={onNavigate}
      title={collapsed ? item.label : undefined}
      className={({ isActive }) =>
        cn(
          ROW,
          collapsed && 'justify-center px-0',
          // The active route is marked three ways — a filled background, a
          // brighter label and a left rule — so it still reads without colour
          // perception.
          isActive ? ROW_CURRENT : ROW_RESTING,
        )
      }
    >
      {({ isActive }) => (
        <>
          {isActive && (
            <span
              className="absolute inset-y-1 left-0 w-0.5 rounded-full bg-accent-400"
              aria-hidden="true"
            />
          )}

          <item.icon
            className={cn('size-5 shrink-0', isActive && 'text-accent-300')}
            aria-hidden="true"
          />

          {collapsed ? (
            <span className="sr-only">{item.label}</span>
          ) : (
            <span className="truncate">{item.label}</span>
          )}
        </>
      )}
    </NavLink>
  );
}

interface ProductMarkProps {
  readonly collapsed?: boolean;
  /**
   * Makes the mark itself the collapse control. Omitted in the mobile drawer,
   * where the panel closes rather than narrows and a rail would mean nothing.
   */
  readonly onToggleCollapsed?: (() => void) | undefined;
}

/**
 * The product identity at the top of the sidebar and the drawer.
 *
 * On the desktop sidebar the mark doubles as the collapse control. It is the
 * largest, most obvious thing in the corner, and reaching for it to fold the
 * menu away is a habit almost every application has already taught. It stays a
 * button and never a link: the reader's page does not change underneath them.
 */
export function ProductMark({ collapsed = false, onToggleCollapsed }: ProductMarkProps) {
  // The wording the brief asks for on the mark itself: shorter than the
  // labelled control at the foot of the menu, which keeps its own words.
  const label = collapsed ? 'Menüyü aç' : 'Menüyü daralt';

  const frame = cn(
    'flex h-header shrink-0 items-center gap-2.5 border-b border-border-inverse',
    collapsed ? 'justify-center px-2' : 'px-4',
  );

  const badge = (
    <span
      className="inline-flex size-8 shrink-0 items-center justify-center rounded-md bg-accent-600"
      aria-hidden="true"
    >
      <HardHat className="size-5 text-neutral-0" />
    </span>
  );

  const wordmark = !collapsed && (
    <span className="truncate text-sm font-semibold tracking-tight text-neutral-0">
      Construction ERP
    </span>
  );

  if (onToggleCollapsed === undefined) {
    return (
      <div className={frame}>
        {badge}
        {wordmark}
      </div>
    );
  }

  return (
    <div className={frame}>
      {/* Only the mark is the control; the wordmark beside it stays plain text,
          so nothing here looks like it navigates somewhere. */}
      <button
        type="button"
        onClick={onToggleCollapsed}
        title={label}
        aria-label={label}
        aria-expanded={!collapsed}
        className={cn(
          'focus-ring inline-flex shrink-0 items-center justify-center rounded-md border-0',
          'bg-transparent p-0 transition-opacity hover:opacity-80',
        )}
      >
        {badge}
      </button>

      {wordmark}
    </div>
  );
}
