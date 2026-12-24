import {randomId} from '$lib/utils';
import {useDrafts, type Drafts} from '../drafts.svelte';

type CommentDraft = {
  /** The id it gets when it is sent, so that one that arrived without an answer is recognised. New with every change. */
  id: string;
  text: string;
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
    this.drafts.set(commentId, {id: randomId(), text});
  }

  delete(id: string): void {
    this.drafts.delete(id);
  }
}

export function useCommentDrafts(): CommentDrafts {
  return new CommentDrafts(useDrafts<CommentDraft>('comment'));
}
