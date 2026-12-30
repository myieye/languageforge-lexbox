import type {ReactNode} from 'react';

// Paths copied from the MDI icons the FW Lite viewer uses (e.g. `i-mdi-layers`).
const paths = {
  'filter-outline': 'M15 19.88c.04.3-.06.62-.29.83a.996.996 0 0 1-1.41 0L9.29 16.7a.99.99 0 0 1-.29-.83v-5.12L4.21 4.62a1 1 0 0 1 .17-1.4c.19-.14.4-.22.62-.22h14c.22 0 .43.08.62.22a1 1 0 0 1 .17 1.4L15 10.75zM7.04 5L11 10.06v5.52l2 2v-7.53L16.96 5z',
  layers: 'm12 16l7.36-5.73L21 9l-9-7l-9 7l1.63 1.27M12 18.54l-7.38-5.73L3 14.07l9 7l9-7l-1.63-1.27z',
};

export default function AppIcon({name, label}: {name: keyof typeof paths; label: string}): ReactNode {
  return (
    <svg
      viewBox="0 0 24 24"
      width="1.2em"
      height="1.2em"
      role="img"
      aria-label={label}
      style={{verticalAlign: '-0.2em'}}>
      <path fill="currentColor" d={paths[name]} />
    </svg>
  );
}
