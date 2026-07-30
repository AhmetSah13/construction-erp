import { HardHat } from 'lucide-react';
import { NavLink } from 'react-router-dom';

import { cn } from '../ui/cn';
import { NAVIGATION } from './navigation';

interface SidebarNavProps {
  /** Icon-only rail. Never set in the drawer, where there is room for the labels. */
  readonly collapsed?: boolean;
  /** Called after a link is followed, so the mobile drawer can close itself. */
  readonly onNavigate?: () => void;
}

/**
 * The main menu itself, without the frame around it. The desktop sidebar and the
 * mobile drawer both render this, so a route added to `NAVIGATION` appears in
 * both without further work.
 */
export default function SidebarNav({ collapsed = false, onNavigate }: SidebarNavProps) {
  return (
    <nav className="flex flex-col gap-5 px-3 py-4" aria-label="Ana menü">
      {NAVIGATION.map((group, index) => (
        <div key={group.title ?? `group-${index}`} className="flex flex-col gap-0.5">
          {group.title !== null && !collapsed && (
            <h2 className="mb-1 px-2.5 text-2xs font-semibold tracking-wider text-neutral-500 uppercase">
              {group.title}
            </h2>
          )}

          {/* Collapsed, the heading has no room; a hairline keeps the grouping
              visible without it. */}
          {group.title !== null && collapsed && (
            <div className="mx-2 mb-2 border-t border-border-inverse" aria-hidden="true" />
          )}

          {group.items.map((item) => (
            <NavLink
              key={item.to}
              to={item.to}
              end={item.end}
              onClick={onNavigate}
              title={collapsed ? item.label : undefined}
              className={({ isActive }) =>
                cn(
                  'focus-ring-inset group relative flex items-center gap-3 rounded-md px-2.5 py-2',
                  'text-sm font-medium transition-colors',
                  collapsed && 'justify-center px-0',
                  isActive
                    ? // The active route is marked three ways — a filled
                      // background, a brighter label and a left rule — so it
                      // still reads without colour perception.
                      'bg-accent-600/20 text-neutral-0'
                    : 'text-neutral-300 hover:bg-white/5 hover:text-neutral-0',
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
          ))}
        </div>
      ))}
    </nav>
  );
}

/** The product identity at the top of the sidebar and the drawer. */
export function ProductMark({ collapsed = false }: { readonly collapsed?: boolean }) {
  return (
    <div
      className={cn(
        'flex h-header shrink-0 items-center gap-2.5 border-b border-border-inverse',
        collapsed ? 'justify-center px-2' : 'px-4',
      )}
    >
      <span
        className="inline-flex size-8 shrink-0 items-center justify-center rounded-md bg-accent-600"
        aria-hidden="true"
      >
        <HardHat className="size-5 text-neutral-0" />
      </span>

      {!collapsed && (
        <span className="truncate text-sm font-semibold tracking-tight text-neutral-0">
          Construction ERP
        </span>
      )}
    </div>
  );
}
