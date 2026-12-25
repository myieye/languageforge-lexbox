import { logger } from '@papi/backend';
import type { IWebViewProvider } from '@papi/core';
import { getErrorMessage, wait } from 'platform-bible-utils';
import { parseLexiconId } from './lexicon-id';
import type { LexiconLookup } from './project-manager';

const FIND_ATTEMPTS = 10;
const FIND_RETRY_DELAY_MS = 1000;

/**
 * Adds the kind to a tab's lexicon when the tab was saved with only the code, by an older version.
 * Paratext restores tabs with what they were opened with, so without a kind the tab would write to
 * another lexicon once an FW Lite one with the same code is added.
 */
export function withLexiconKind(
  provider: IWebViewProvider,
  findId: LexiconLookup['findId'],
): IWebViewProvider {
  return {
    async getWebView(...args) {
      const webView = await provider.getWebView(...args);
      if (!webView || !('lexiconCode' in webView)) return webView;
      const { lexiconCode } = webView;
      if (typeof lexiconCode !== 'string' || !lexiconCode || parseLexiconId(lexiconCode).type)
        return webView;
      return { ...webView, lexiconCode: await findIdOnceStarted(lexiconCode, findId) };
    },
  };
}

/** Tabs are restored while FW Lite is still starting, so it gets some time to answer. */
async function findIdOnceStarted(
  lexiconCode: string,
  findId: LexiconLookup['findId'],
  attempts = FIND_ATTEMPTS,
): Promise<string> {
  try {
    return (await findId(lexiconCode)) ?? lexiconCode;
  } catch (e) {
    if (attempts <= 1) {
      logger.warn(`Could not find the kind of lexicon '${lexiconCode}':`, getErrorMessage(e));
      return lexiconCode;
    }
    await wait(FIND_RETRY_DELAY_MS);
    return findIdOnceStarted(lexiconCode, findId, attempts - 1);
  }
}
