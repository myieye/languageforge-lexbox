import type {ISemanticDomain} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

export type Domain = ReadonlyDeep<ISemanticDomain>;

export interface DomainNode {
  domain: Domain;
  parent?: DomainNode;
  children: DomainNode[];
}

/** The domains by their numbers. A domain whose parent is missing hangs on the closest one that exists. */
export class DomainTree {
  readonly roots: DomainNode[] = [];
  /** Every domain, parents before their children */
  readonly nodes: DomainNode[];
  readonly #byId = new Map<string, DomainNode>();

  constructor(domains: readonly Domain[]) {
    const byCode = new Map<string, DomainNode>();
    this.nodes = [...domains]
      .sort((a, b) => a.code.localeCompare(b.code, 'en', {numeric: true}))
      .map(domain => ({domain, children: []}));
    for (const node of this.nodes) {
      this.#byId.set(node.domain.id, node);
      const code = node.domain.code;
      if (!byCode.has(code)) byCode.set(code, node);
      for (let end = code.lastIndexOf('.'); end > 0 && !node.parent; end = code.lastIndexOf('.', end - 1)) {
        node.parent = byCode.get(code.slice(0, end));
      }
      (node.parent?.children ?? this.roots).push(node);
    }
  }

  get(id: string): DomainNode | undefined {
    return this.#byId.get(id);
  }

  /** The domain after this one that `accept` takes, starting over at the end of the list. */
  next(id: string | undefined, accept: (node: DomainNode) => boolean = () => true): DomainNode | undefined {
    const start = id ? this.nodes.findIndex(node => node.domain.id === id) : -1;
    const rest = [...this.nodes.slice(start + 1), ...this.nodes.slice(0, Math.max(start, 0))];
    return rest.find(accept);
  }

  path(node: DomainNode): DomainNode[] {
    return node.parent ? [...this.path(node.parent), node.parent] : [];
  }
}

export interface Coverage {
  covered: number;
  total: number;
}

export function coverage(nodes: readonly DomainNode[], hasWords: (domainId: string) => boolean): Coverage {
  const result = {covered: 0, total: 0};
  for (const node of nodes) {
    const below = coverage(node.children, hasWords);
    result.covered += below.covered + (hasWords(node.domain.id) ? 1 : 0);
    result.total += below.total + 1;
  }
  return result;
}
