import unittest


class PlaceholderTest(unittest.TestCase):
    # 集計スクリプトのテストが入るまでの仮のテスト(テスト 0 件だと unittest が失敗するため)
    def test_placeholder(self):
        self.assertTrue(True)


if __name__ == "__main__":
    unittest.main()
