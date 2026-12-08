import paths from './icon-paths.json';

/**
 * Line icons (Lucide style: 24x24 box, stroke ~1.9, round caps) as SVG path data, bundled so nothing is fetched.
 * The JSON is shared with the C# apps: BydShare.Core.Tests verifies IconPaths.cs against it.
 */
export const ICON_PATHS = paths;

export type IconName = keyof typeof paths;
