import {randomId} from '$lib/utils';
import {useProjectContext} from '$project/project-context.svelte';
import {useDrafts, type Drafts} from '../drafts.svelte';

type CommentDraft = {
  text: string;
  /** The id the comment gets, so that one that arrived without an answer is recognised, and isn't added twice. */
  id: string;
  /** The id the conversation gets, if it is a new one. */
  threadId: string;
  /** Set once it was sent. */
  sentText?: string;
};

/** By the id of the word for a new conversation, of the conversation for a reply, or of the comment that is edited. */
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

  /** An existing comment can be emptied, which must not bring back its old text. */
  writeEdit(commentId: string, text: string): void {
    const draft = this.drafts.get(commentId) ?? {id: randomId(), threadId: randomId()};
    this.drafts.set(commentId, {...draft, text});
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
  // By user, so that nobody sends what the previous user of this computer wrote
  const userId = useProjectContext().projectData?.lastUserId;
  return new CommentDrafts(useDrafts<CommentDraft>('comment', userId));
}
