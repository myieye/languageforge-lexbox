import {randomId} from '$lib/utils';
import {useDrafts, type Drafts} from '../drafts.svelte';
import {same} from '../merge-edit';
import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
import type {CommentSubject} from './comment-subjects';

type CommentDraft = {
  text: string;
  /** The id the comment gets, so that one that arrived without an answer is recognised, and isn't added twice. */
  id: string;
  /** The id the conversation gets, if it is a new one. */
  threadId: string;
  /** Set once it was sent. */
  sentText?: string;
  /** What the comment that is edited said then, to notice a newer text. */
  startedFrom?: string;
  /** What a new conversation is about, to find it even if that is deleted meanwhile. */
  about?: Pick<CommentSubject, 'type' | 'id'> & {entryId: string};
};

/** By the id of the word, meaning or example for a new conversation, of the conversation for a reply, or of the comment that is edited. */
class CommentDrafts {
  constructor(private readonly drafts: Drafts<CommentDraft>) {}

  get(id: string): CommentDraft | undefined {
    return this.drafts.get(id);
  }

  text(id: string): string {
    return this.drafts.get(id)?.text ?? '';
  }

  write(id: string, text: string): void {
    if (text) this.writeEdit(id, text);
    else this.delete(id);
  }

  writeNew(about: NonNullable<CommentDraft['about']>, text: string): void {
    this.write(about.id, text);
    const draft = this.drafts.get(about.id);
    if (draft && !draft.about) this.drafts.set(about.id, {...draft, about});
  }

  /** What is written about in an entry, latest first. */
  newIn(entryId: string): NonNullable<CommentDraft['about']>[] {
    return this.drafts.newestFirst.flatMap(({about}) => about?.entryId === entryId ? about : []);
  }

  /** An existing comment can be emptied, which must not bring back its old text. `startedFrom` counts only the first time. */
  writeEdit(commentId: string, text: string, startedFrom?: string): void {
    const draft = this.drafts.get(commentId) ?? {id: randomId(), threadId: randomId(), startedFrom};
    this.drafts.set(commentId, {...draft, text});
  }

  /** The own text arrived after all, so the draft changes that one now. */
  startFrom(commentId: string, startedFrom: string): void {
    const draft = this.drafts.get(commentId);
    if (draft && draft.startedFrom !== startedFrom) this.drafts.set(commentId, {...draft, startedFrom});
  }

  /** The ids of the comments that are edited. */
  get edited(): string[] {
    return this.drafts.ids.filter((id) => this.drafts.get(id)?.startedFrom !== undefined);
  }

  /** What somebody wrote since the edit began, if saving it would replace that. */
  newerText({id, text}: Pick<IUserComment, 'id' | 'text'>): string | undefined {
    const draft = this.drafts.get(id);
    if (draft?.startedFrom === undefined || same(draft.startedFrom, text) || same(draft.text.trim(), text)) return;
    return text;
  }

  markSent(id: string): void {
    const draft = this.drafts.get(id);
    if (draft) this.drafts.set(id, {...draft, sentText: draft.text});
  }

  delete(id: string): void {
    this.drafts.delete(id);
  }
}

export function useCommentDrafts(): CommentDrafts {
  return new CommentDrafts(useDrafts<CommentDraft>('comment'));
}
