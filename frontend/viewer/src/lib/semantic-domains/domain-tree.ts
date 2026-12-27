const segmentCollator = new Intl.Collator(undefined, {numeric: true});

/** By number, so 1.10 comes after 1.9, and each domain is followed by the ones below it */
export function compareDomainCodes(a: string, b: string): number {
  const aSegments = a.split('.');
  const bSegments = b.split('.');
  for (let i = 0; i < Math.min(aSegments.length, bSegments.length); i++) {
    const result = segmentCollator.compare(aSegments[i], bSegments[i]);
    if (result) return result;
  }
  return aSegments.length - bSegments.length;
}

/**
 * The parent of each domain, by the domain's id. Only the codes hold the hierarchy: 1.2.3 is below 1.2, or below 1 if
 * there is no 1.2. A domain without any ancestor in the list isn't in the result.
 */
export function findDomainParents<T extends {id: string; code: string}>(domains: readonly T[]): Map<string, T> {
  const byCode = new Map<string, T>();
  for (const domain of domains) {
    if (domain.code && !byCode.has(domain.code)) byCode.set(domain.code, domain);
  }
  const parents = new Map<string, T>();
  for (const {id, code} of domains) {
    for (let end = code.lastIndexOf('.'); end > 0; end = code.lastIndexOf('.', end - 1)) {
      const parent = byCode.get(code.slice(0, end));
      if (!parent) continue;
      parents.set(id, parent);
      break;
    }
  }
  return parents;
}
