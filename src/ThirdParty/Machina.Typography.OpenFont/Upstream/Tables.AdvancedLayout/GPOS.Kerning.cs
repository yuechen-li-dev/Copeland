using System;
using System.Collections.Generic;

namespace Typography.OpenFont.Tables
{
    public partial class GPOS
    {
        private const uint DefaultScriptTag = 0x44464c54; // DFLT
        private const uint KerningFeatureTag = 0x6b65726e; // kern

        /// <summary>
        /// Gets the active horizontal kerning feature's lookups in LookupList order.
        /// </summary>
        /// <param name="scriptTag">Four OpenType tag bytes packed in big-endian order.</param>
        /// <param name="languageTag">Four OpenType tag bytes, or zero for the script's default language.</param>
        public IReadOnlyList<LookupTable> GetKerningLookups(uint scriptTag, uint languageTag = 0)
        {
            ScriptTable script = ScriptList?[scriptTag] ?? ScriptList?[DefaultScriptTag];
            FeatureList.FeatureTable[] features = FeatureList?.featureTables;
            if (script == null || features == null)
            {
                return Array.Empty<LookupTable>();
            }

            ScriptTable.LangSysTable language = script.defaultLang;
            if (languageTag != 0)
            {
                foreach (ScriptTable.LangSysTable candidate in script.langSysTables)
                {
                    if (candidate.langSysTagIden == languageTag)
                    {
                        language = candidate;
                        break;
                    }
                }
            }
            if (language == null)
            {
                return Array.Empty<LookupTable>();
            }

            var indices = new SortedSet<ushort>();
            if (language.HasRequireFeature)
            {
                AddFeature(language.RequiredFeatureIndex);
            }
            foreach (ushort index in language.featureIndexList)
            {
                AddFeature(index);
            }

            var lookups = new LookupTable[indices.Count];
            int position = 0;
            foreach (ushort index in indices)
            {
                lookups[position++] = _lookupList[index];
            }
            return lookups;

            void AddFeature(ushort index)
            {
                if (index >= features.Length || features[index].FeatureTag != KerningFeatureTag)
                {
                    return;
                }
                foreach (ushort lookupIndex in features[index].LookupListIndices)
                {
                    if (lookupIndex < _lookupList.Count)
                    {
                        indices.Add(lookupIndex);
                    }
                }
            }
        }
    }
}
