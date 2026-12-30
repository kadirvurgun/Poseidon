// UAT-QA-031: a notice is split into the fact a reader needs now (its first sentence, visible) and the standing explanation
// that follows it (what it does not decide, prove or mean), which goes into the closed About note of the same place.
/** The first sentence of a notice. */
export const firstSentence = (text: string) => /^.+?(?:[.!?](?=\s|$)|[。！？।])/su.exec(text)?.[0] ?? text
/** What follows the first sentence (an empty list's "this does not prove ..."): it goes into the About note, the fact stays visible. */
export const afterFirstSentence = (text: string) => text.slice(firstSentence(text).length).trim()
