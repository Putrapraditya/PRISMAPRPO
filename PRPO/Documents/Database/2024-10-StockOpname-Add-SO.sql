IF COL_LENGTH('dbo.TrStockOpnameDtl', 'SO') IS NULL
BEGIN
    ALTER TABLE dbo.TrStockOpnameDtl
        ADD [SO] BIT NOT NULL CONSTRAINT DF_TrStockOpnameDtl_SO DEFAULT (0) WITH VALUES;
END
GO

IF OBJECT_ID('DF_TrStockOpnameDtl_SO', 'D') IS NOT NULL
BEGIN
    PRINT 'Column [SO] added to dbo.TrStockOpnameDtl with default constraint DF_TrStockOpnameDtl_SO.';
END
ELSE
BEGIN
    PRINT 'Column [SO] already exists on dbo.TrStockOpnameDtl. No changes applied.';
END
GO
