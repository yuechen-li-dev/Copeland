// Portable patterns read the same in JavaScript and .NET; ASCII case mapping is exact on both.
function words(text: string): string[] {
  return String.Matches(String.AsciiLower(text), "[a-z]+(?:'[a-z]+)?");
}

function numbers(text: string): string[] {
  return String.Matches(text, "-?\d{1,3}(?:,\d{3})*");
}
